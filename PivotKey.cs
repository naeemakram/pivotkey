// PivotKey - toggle a monitor between landscape and portrait.
// Single-file WinForms app for .NET Framework 4.x (C# 5), built with the
// csc.exe that ships with Windows. See build.bat.
//
// Usage:
//   PivotKey.exe                      open the window
//   PivotKey.exe --tray               start hidden in the tray
//   PivotKey.exe --hide               send the running copy to the tray (taskbar jump list)
//   PivotKey.exe --exit               quit the running copy (taskbar jump list)
//   PivotKey.exe --toggle             toggle the HDMI/external screen, confirm, exit
//   PivotKey.exe --toggle --flipped   same, but portrait = 270 degrees
//   PivotKey.exe --toggle --display \\.\DISPLAY2 --timeout 10
//
// How it works: docs/pivotkey-flow.html (flow charts made with the flow-chart skill,
// https://github.com/naeemakram/flow-chart-skill, from docs/pivotkey-flow.spec.json).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle(PivotKey.AppInfo.Name)]
[assembly: AssemblyProduct(PivotKey.AppInfo.Name)]
[assembly: AssemblyDescription("Toggle a monitor between landscape and portrait.")]
[assembly: AssemblyCompany(PivotKey.AppInfo.Author)]
[assembly: AssemblyCopyright(PivotKey.AppInfo.Copyright)]
[assembly: AssemblyVersion(PivotKey.AppInfo.Version)]
[assembly: AssemblyFileVersion(PivotKey.AppInfo.Version)]

namespace PivotKey
{
    static class AppInfo
    {
        // Bump this for every release. It feeds the assembly version and the About box.
        public const string Version = "1.7.0";
        public const string Name = "PivotKey";
        public const string Author = "Naeem Akram Malik";
        public const string Copyright = "Copyright (c) 2026 Naeem Akram Malik";
        public const string LinkedIn = "https://www.linkedin.com/in/naeemakrammalik/";

        static Icon icon;

        // PivotKey.ico is embedded by build.bat (/resource). Null if missing: forms then use the default.
        public static Icon Icon
        {
            get
            {
                if (icon == null)
                {
                    try
                    {
                        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("PivotKey.ico"))
                            if (s != null) icon = new Icon(s);
                    }
                    catch { }
                }
                return icon;
            }
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
            public int dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        public const int ENUM_CURRENT_SETTINGS = -1;
        public const int CDS_UPDATEREGISTRY = 0x01;
        public const int DM_DISPLAYORIENTATION = 0x00000080;
        public const int DM_PELSWIDTH = 0x00080000;
        public const int DM_PELSHEIGHT = 0x00100000;
        public const int ATTACHED_TO_DESKTOP = 0x1;
        public const int PRIMARY_DEVICE = 0x4;
        public const uint EDD_GET_DEVICE_INTERFACE_NAME = 0x1;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwflags, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public const int WM_HOTKEY = 0x0312;
        public const int WM_DISPLAYCHANGE = 0x007E, WM_POWERBROADCAST = 0x0218;
        public const int PBT_APMSUSPEND = 0x4, PBT_APMRESUMESUSPEND = 0x7, PBT_APMRESUMEAUTOMATIC = 0x12;
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        // --- Window layout (see WindowLayout) ---
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor, rcWork;
            public int dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        public const uint GW_OWNER = 4;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int DWMWA_CLOAKED = 14;
        public const uint MONITOR_DEFAULTTONULL = 0;
        public const int SW_MAXIMIZE = 3, SW_RESTORE = 9;
        public const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

        public static DEVMODE NewDevMode()
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            return dm;
        }

        public static DISPLAY_DEVICE NewDisplayDevice()
        {
            DISPLAY_DEVICE d = new DISPLAY_DEVICE();
            d.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            return d;
        }
    }

    // Settings stored under HKCU\Software\PivotKey.
    static class Prefs
    {
        public const string Key = @"Software\PivotKey";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "PivotKey";

        // The app was called "Display Rotator" before 1.6.0. Carry its settings, its Start with Windows entry and
        // its saved window layouts over once, then remove the old registry entries.
        const string OldKey = @"Software\DisplayRotator";
        const string OldRunValue = "DisplayRotator";

        public static void MigrateFromDisplayRotator()
        {
            try
            {
                using (RegistryKey oldKey = Registry.CurrentUser.OpenSubKey(OldKey))
                {
                    if (oldKey != null)
                    {
                        using (RegistryKey existing = Registry.CurrentUser.OpenSubKey(Key))
                        {
                            if (existing == null)
                                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                                    foreach (string name in oldKey.GetValueNames())
                                        k.SetValue(name, oldKey.GetValue(name), oldKey.GetValueKind(name));
                        }
                    }
                }
                if (Registry.CurrentUser.OpenSubKey(OldKey) != null) Registry.CurrentUser.DeleteSubKeyTree(OldKey, false);

                bool hadRun;
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    hadRun = run != null && run.GetValue(OldRunValue) != null;
                    if (hadRun) run.DeleteValue(OldRunValue, false);
                }
                if (hadRun) StartWithWindows = true;
            }
            catch { }

            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string oldFile = Path.Combine(local, @"DisplayRotator\layouts.txt");
                string newFile = Path.Combine(local, @"PivotKey\layouts.txt");
                if (File.Exists(oldFile) && !File.Exists(newFile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(newFile));
                    File.Move(oldFile, newFile);
                    try { Directory.Delete(Path.GetDirectoryName(oldFile)); } catch { }   // only if now empty
                }
            }
            catch { }
        }

        public static int GetInt(string name, int defaultValue)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return v == null ? defaultValue : Convert.ToInt32(v);
                }
            }
            catch { return defaultValue; }
        }

        public static void SetInt(string name, int value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                    k.SetValue(name, value, RegistryValueKind.DWord);
            }
            catch { }
        }

        public static string GetString(string name, string defaultValue)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return v == null ? defaultValue : v.ToString();
                }
            }
            catch { return defaultValue; }
        }

        public static void SetString(string name, string value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                    k.SetValue(name, value ?? "", RegistryValueKind.String);
            }
            catch { }
        }

        public static bool KeepInTray
        {
            get { return GetInt("KeepInTray", 1) == 1; }
            set { SetInt("KeepInTray", value ? 1 : 0); }
        }

        // Why the last StartWithWindows = true didn't take effect (packaged build only), or null.
        public static string StartupProblem;

        // Unpackaged (GitHub) build: a value under HKCU\...\Run that starts the app hidden in the tray at sign-in.
        // MSIX (Store) build: the Run key is virtualized there, so it uses the package's StartupTask instead.
        public static bool StartWithWindows
        {
            get
            {
                if (Package.IsPackaged)
                {
                    try { return StartupTaskHelper.IsEnabled(); }
                    catch { return false; }
                }
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue(RunValue) != null;
                }
                catch { return false; }
            }
            set
            {
                StartupProblem = null;
                if (Package.IsPackaged)
                {
                    try { StartupProblem = StartupTaskHelper.SetEnabled(value); }
                    catch (Exception ex) { StartupProblem = ex.Message; }
                    return;
                }
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\" --tray");
                        else k.DeleteValue(RunValue, false);
                    }
                }
                catch { }
            }
        }
    }

    // Is this process running from an MSIX package (Microsoft Store build)?
    static class Package
    {
        const int APPMODEL_ERROR_NO_PACKAGE = 15700;
        static int state = -1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetCurrentPackageFullName(ref int length, System.Text.StringBuilder name);

        public static bool IsPackaged
        {
            get
            {
                if (state < 0)
                {
                    try
                    {
                        int length = 0;
                        state = GetCurrentPackageFullName(ref length, null) == APPMODEL_ERROR_NO_PACKAGE ? 0 : 1;
                    }
                    catch { state = 0; }   // Before Windows 8 the function doesn't exist.
                }
                return state == 1;
            }
        }
    }

    // The desktop:StartupTask declared in AppxManifest.xml (packaged build only). Uses WinRT, so it must only be
    // called when Package.IsPackaged is true; the methods are kept out of line so nothing loads WinRT otherwise.
    static class StartupTaskHelper
    {
        const string TaskId = "PivotKeyStartup";

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static global::Windows.ApplicationModel.StartupTask Get()
        {
            return Wait(global::Windows.ApplicationModel.StartupTask.GetAsync(TaskId));
        }

        // Block until a WinRT async operation finishes. (AsTask() would need the SDK's union Windows.winmd,
        // which the built-in csc doesn't have; the split System32\WinMetadata files are enough for this.)
        static T Wait<T>(global::Windows.Foundation.IAsyncOperation<T> op)
        {
            using (System.Threading.ManualResetEvent done = new System.Threading.ManualResetEvent(false))
            {
                op.Completed = delegate { done.Set(); };
                if (!done.WaitOne(10000)) throw new TimeoutException("Windows didn't answer the startup task request.");
                return op.GetResults();
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static bool IsEnabled()
        {
            global::Windows.ApplicationModel.StartupTaskState s = Get().State;
            return s == global::Windows.ApplicationModel.StartupTaskState.Enabled
                || s == global::Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }

        // Returns null on success, otherwise a message for the user.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static string SetEnabled(bool on)
        {
            global::Windows.ApplicationModel.StartupTask task = Get();
            if (!on)
            {
                task.Disable();
                return null;
            }
            global::Windows.ApplicationModel.StartupTaskState s = Wait(task.RequestEnableAsync());
            switch (s)
            {
                case global::Windows.ApplicationModel.StartupTaskState.Enabled:
                case global::Windows.ApplicationModel.StartupTaskState.EnabledByPolicy:
                    return null;
                case global::Windows.ApplicationModel.StartupTaskState.DisabledByUser:
                    return "Starting PivotKey with Windows was turned off in Settings > Apps > Startup (or Task Manager). " +
                           "Turn it back on there.";
                case global::Windows.ApplicationModel.StartupTaskState.DisabledByPolicy:
                    return "Starting PivotKey with Windows is blocked by a policy on this PC.";
                default:
                    return "Windows didn't allow PivotKey to start with Windows.";
            }
        }

        // True when Windows started the app through the startup task (at sign-in).
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static bool LaunchedAtStartup()
        {
            global::Windows.ApplicationModel.Activation.IActivatedEventArgs a =
                global::Windows.ApplicationModel.AppInstance.GetActivatedEventArgs();
            return a != null && a.Kind == global::Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
        }
    }

    static class Hotkeys
    {
        // Index = action: 0 toggle, 1 landscape, 2 portrait (90), 3 portrait flipped (270), 4 restore window layout.
        public static readonly string[] Names =
            { "Toggle", "Landscape", "Portrait (90\u00B0)", "Portrait flipped (270\u00B0)", "Restore window layout" };
        public const int RestoreAction = 4;
        // Orientation per action (-1 = toggle); not used for RestoreAction.
        public static readonly int[] Orientations = { -1, 0, 1, 3, -1 };
        static readonly string[] RegNames =
            { "HotkeyToggle", "HotkeyLandscape", "HotkeyPortrait", "HotkeyPortraitFlipped", "HotkeyRestore" };
        public static readonly Keys[] Defaults =
        {
            Keys.Control | Keys.Alt | Keys.Down,
            Keys.Control | Keys.Alt | Keys.Up,
            Keys.Control | Keys.Alt | Keys.Right,
            Keys.Control | Keys.Alt | Keys.Left,
            Keys.Control | Keys.Alt | Keys.Home
        };

        public static Keys[] Load()
        {
            Keys[] keys = new Keys[Defaults.Length];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = (Keys)Prefs.GetInt(RegNames[i], (int)Defaults[i]);
            return keys;
        }

        public static void Save(Keys[] keys)
        {
            for (int i = 0; i < keys.Length; i++) Prefs.SetInt(RegNames[i], (int)keys[i]);
        }

        public static bool IsModifierKey(Keys code)
        {
            return code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu ||
                   code == Keys.LControlKey || code == Keys.RControlKey || code == Keys.LShiftKey ||
                   code == Keys.RShiftKey || code == Keys.LMenu || code == Keys.RMenu ||
                   code == Keys.LWin || code == Keys.RWin;
        }

        // A global hotkey must use Ctrl or Alt, so plain typing is never captured.
        public static bool IsValid(Keys k)
        {
            Keys code = k & Keys.KeyCode;
            return code != Keys.None && !IsModifierKey(code) && (k & (Keys.Control | Keys.Alt)) != 0;
        }

        public static string Format(Keys k)
        {
            if (k == Keys.None) return "(none)";
            string s = "";
            if ((k & Keys.Control) != 0) s += "Ctrl+";
            if ((k & Keys.Alt) != 0) s += "Alt+";
            if ((k & Keys.Shift) != 0) s += "Shift+";
            Keys code = k & Keys.KeyCode;
            if (code >= Keys.D0 && code <= Keys.D9) return s + (char)('0' + (code - Keys.D0));
            return s + code;
        }

        public static bool Register(IntPtr hwnd, int id, Keys k)
        {
            uint mods = Native.MOD_NOREPEAT;
            if ((k & Keys.Control) != 0) mods |= Native.MOD_CONTROL;
            if ((k & Keys.Alt) != 0) mods |= Native.MOD_ALT;
            if ((k & Keys.Shift) != 0) mods |= Native.MOD_SHIFT;
            return Native.RegisterHotKey(hwnd, id, mods, (uint)(k & Keys.KeyCode));
        }
    }

    // Text box that records a key combination instead of text.
    class HotkeyBox : TextBox
    {
        Keys value;

        public HotkeyBox()
        {
            ReadOnly = true;
            BackColor = SystemColors.Window;
            ShortcutsEnabled = false;
            Width = 200;
        }

        public Keys Value
        {
            get { return value; }
            set { this.value = value; Text = Hotkeys.Format(value); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            bool plain = (keyData & Keys.Modifiers) == Keys.None;
            if (plain && (code == Keys.Tab || code == Keys.Escape || code == Keys.Enter))
                return base.ProcessCmdKey(ref msg, keyData);
            if (plain && (code == Keys.Back || code == Keys.Delete)) { Value = Keys.None; return true; }
            if (Hotkeys.IsValid(keyData)) Value = keyData;
            return true;
        }
    }

    class HotkeysForm : Form
    {
        readonly HotkeyBox[] boxes = new HotkeyBox[Hotkeys.Names.Length];

        public Keys[] Values
        {
            get
            {
                Keys[] k = new Keys[boxes.Length];
                for (int i = 0; i < boxes.Length; i++) k[i] = boxes[i].Value;
                return k;
            }
        }

        public HotkeysForm(Keys[] current, string[] failed)
        {
            Text = "Keyboard shortcuts";
            if (AppInfo.Icon != null) Icon = AppInfo.Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.AutoSize = true;
            layout.Padding = new Padding(16);
            layout.ColumnCount = 2;

            Label hint = new Label();
            hint.Text = "These work anywhere while PivotKey is running (also from the tray).\n" +
                        "Click a box and press the new keys. They must include Ctrl or Alt.\n" +
                        "Backspace clears a shortcut.";
            hint.AutoSize = true;
            hint.Margin = new Padding(0, 0, 0, 12);
            layout.Controls.Add(hint);
            layout.SetColumnSpan(hint, 2);

            for (int i = 0; i < boxes.Length; i++)
            {
                Label l = new Label();
                l.Text = Hotkeys.Names[i] + ":";
                l.AutoSize = true;
                l.Anchor = AnchorStyles.Left;
                boxes[i] = new HotkeyBox();
                boxes[i].Value = current[i];
                layout.Controls.Add(l);
                layout.Controls.Add(boxes[i]);
            }

            if (failed != null && failed.Length > 0)
            {
                Label warn = new Label();
                warn.Text = "Already used by another program: " + string.Join(", ", failed) + ".";
                warn.AutoSize = true;
                warn.MaximumSize = new Size(420, 0);
                warn.ForeColor = Color.Firebrick;
                warn.Margin = new Padding(0, 8, 0, 0);
                layout.Controls.Add(warn);
                layout.SetColumnSpan(warn, 2);
            }

            Button reset = new Button();
            reset.Text = "&Reset to defaults";
            reset.AutoSize = true;
            reset.Click += delegate { for (int i = 0; i < boxes.Length; i++) boxes[i].Value = Hotkeys.Defaults[i]; };

            Button ok = new Button();
            ok.Text = "OK";
            ok.AutoSize = true;
            ok.MinimumSize = new Size(80, 0);
            ok.Click += delegate { if (CheckDuplicates()) DialogResult = DialogResult.OK; };

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.AutoSize = true;
            cancel.MinimumSize = new Size(80, 0);
            cancel.DialogResult = DialogResult.Cancel;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Fill;
            buttons.Margin = new Padding(0, 16, 0, 0);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(reset);
            layout.Controls.Add(buttons);
            layout.SetColumnSpan(buttons, 2);

            Controls.Add(layout);
            CancelButton = cancel;
        }

        bool CheckDuplicates()
        {
            for (int i = 0; i < boxes.Length; i++)
                for (int j = i + 1; j < boxes.Length; j++)
                    if (boxes[i].Value != Keys.None && boxes[i].Value == boxes[j].Value)
                    {
                        MessageBox.Show(this, Hotkeys.Format(boxes[i].Value) + " is used for both \"" +
                            Hotkeys.Names[i] + "\" and \"" + Hotkeys.Names[j] + "\".", Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
            return true;
        }
    }

    // Settings > Window layouts...: the programs whose windows PivotKey never moves, and "Restore now".
    class LayoutsForm : Form
    {
        readonly ListBox list = new ListBox();
        readonly ComboBox appBox = new ComboBox();

        public bool RestoreRequested;

        public List<string> Ignored
        {
            get
            {
                List<string> l = new List<string>();
                foreach (object o in list.Items) l.Add((string)o);
                return l;
            }
        }

        public LayoutsForm()
        {
            Text = "Window layouts";
            if (AppInfo.Icon != null) Icon = AppInfo.Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.AutoSize = true;
            layout.Padding = new Padding(16);
            layout.ColumnCount = 2;

            Label hint = new Label();
            hint.Text = AppInfo.Name + " saves where your windows are for each monitor setup (which screens are " +
                        "connected, and how they are turned). After sleep, docking, or a screen being plugged in or " +
                        "out, it puts them back. Windows that stay put for about 15 seconds are saved.\n\n" +
                        "Never move windows of these programs:";
            hint.AutoSize = true;
            hint.MaximumSize = new Size(440, 0);
            hint.Margin = new Padding(0, 0, 0, 8);
            layout.Controls.Add(hint);
            layout.SetColumnSpan(hint, 2);

            list.Width = 300;
            list.Height = 120;
            list.Sorted = true;
            foreach (string s in WindowLayout.IgnoredApps) list.Items.Add(s);
            Button remove = new Button();
            remove.Text = "Re&move";
            remove.AutoSize = true;
            remove.Click += delegate { if (list.SelectedItem != null) list.Items.Remove(list.SelectedItem); };
            remove.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            layout.Controls.Add(list);
            layout.Controls.Add(remove);

            appBox.DropDownStyle = ComboBoxStyle.DropDown;
            appBox.Width = 300;
            try { foreach (string s in WindowLayout.OpenApps()) appBox.Items.Add(s); } catch { }
            Button add = new Button();
            add.Text = "&Add";
            add.AutoSize = true;
            add.Click += delegate
            {
                string n = WindowLayout.NormalizeApp(appBox.Text);
                if (n.Length > 0 && n.IndexOf(';') < 0 && !list.Items.Contains(n)) list.Items.Add(n);
                appBox.Text = "";
            };
            Label addHint = new Label();
            addHint.Text = "Pick a program with an open window, or type its name (for example notepad.exe):";
            addHint.AutoSize = true;
            addHint.Margin = new Padding(0, 8, 0, 4);
            layout.Controls.Add(addHint);
            layout.SetColumnSpan(addHint, 2);
            layout.Controls.Add(appBox);
            layout.Controls.Add(add);

            Button restore = new Button();
            restore.Text = "&Restore now";
            restore.AutoSize = true;
            restore.Click += delegate { RestoreRequested = true; DialogResult = DialogResult.OK; };

            Button ok = new Button();
            ok.Text = "OK";
            ok.AutoSize = true;
            ok.MinimumSize = new Size(80, 0);
            ok.DialogResult = DialogResult.OK;

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.AutoSize = true;
            cancel.MinimumSize = new Size(80, 0);
            cancel.DialogResult = DialogResult.Cancel;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Fill;
            buttons.Margin = new Padding(0, 16, 0, 0);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(restore);
            layout.Controls.Add(buttons);
            layout.SetColumnSpan(buttons, 2);

            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }

    class DisplayInfo
    {
        public string DeviceName;
        public string MonitorName;
        public string Connection;
        public bool Primary;
        public int Width, Height, Orientation;

        public bool IsPortrait { get { return Orientation % 2 == 1; } }

        public override string ToString()
        {
            string[] names = { "Landscape", "Portrait", "Landscape (flipped)", "Portrait (flipped)" };
            return string.Format("{0}  -  {1}  -  {2} x {3}  -  {4}{5}",
                DeviceName.Replace(@"\\.\", ""), Connection, Width, Height,
                names[Orientation & 3], Primary ? "  (main)" : "");
        }
    }

    class WinRec
    {
        public IntPtr Hwnd;
        public uint Pid;
        public bool Maximized;
        public string Device;
        public Native.RECT Rect;
    }

    // Remembers where windows were for each monitor setup (Displays.SetupKey: which monitors, where, size and rotation)
    // and puts them back. Windows moves and resizes windows when a screen is rotated, after sleep, and when monitors
    // are plugged in or out, but never restores them. Used by the rotation path (Displays.ChangeWithConfirm) and by
    // LayoutKeeper (automatic restore after monitor changes).
    // Layouts are kept in %LOCALAPPDATA%\PivotKey\layouts.txt, so the tray app and --toggle share them.
    static class WindowLayout
    {
        static readonly List<Timer> pending = new List<Timer>();

        // "Restore window positions after rotating".
        public static bool Enabled
        {
            get { return Prefs.GetInt("RestoreWindows", 1) == 1; }
            set { Prefs.SetInt("RestoreWindows", value ? 1 : 0); }
        }

        // Programs whose windows are never captured or moved, e.g. "notepad.exe". Stored as "a.exe;b.exe".
        public static List<string> IgnoredApps
        {
            get
            {
                List<string> list = new List<string>();
                foreach (string s in Prefs.GetString("IgnoreApps", "").Split(';'))
                {
                    string n = NormalizeApp(s);
                    if (n.Length > 0 && !list.Contains(n)) list.Add(n);
                }
                return list;
            }
            set { Prefs.SetString("IgnoreApps", string.Join(";", value.ToArray())); }
        }

        public static string NormalizeApp(string name)
        {
            string n = (name ?? "").Trim().ToLowerInvariant();
            if (n.Length > 0 && !n.EndsWith(".exe")) n += ".exe";
            return n;
        }

        // Process name of a window's owner as "name.exe" (lower case), or "" if it can't be read.
        public static string AppName(uint pid)
        {
            try
            {
                using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName.ToLowerInvariant() + ".exe";
            }
            catch { return ""; }
        }

        static string FilePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"PivotKey\layouts.txt");
            }
        }

        // Read and move windows in physical pixels, whatever DPI each monitor uses.
        static IntPtr EnterPerMonitorDpi()
        {
            try { return Native.SetThreadDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; }
        }

        static void LeaveDpi(IntPtr old)
        {
            if (old == IntPtr.Zero) return;
            try { Native.SetThreadDpiAwarenessContext(old); } catch (EntryPointNotFoundException) { }
        }

        public static string MonitorDevice(IntPtr hwnd)
        {
            IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONULL);
            if (mon == IntPtr.Zero) return null;
            Native.MONITORINFOEX mi = new Native.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
            return Native.GetMonitorInfo(mon, ref mi) ? mi.szDevice : null;
        }

        // Normal app windows only: visible, not minimized, unowned, not tool windows, not cloaked, has a title.
        static bool IsCandidate(IntPtr h, uint selfPid)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return false;
            if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
            if ((Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) return false;
            if (Native.GetWindowTextLength(h) == 0) return false;
            int cloaked;
            try
            {
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return false;
            }
            catch (DllNotFoundException) { }
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            return pid != selfPid;
        }

        // Windows on one display, or on all displays when device is null. Skips ignored programs.
        public static List<WinRec> Capture(string device)
        {
            return Capture(device, true);
        }

        public static List<WinRec> Capture(string device, bool skipIgnored)
        {
            List<WinRec> list = new List<WinRec>();
            uint self = (uint)Process.GetCurrentProcess().Id;
            List<string> ignored = skipIgnored ? IgnoredApps : new List<string>();
            Dictionary<uint, bool> skipPid = new Dictionary<uint, bool>();
            IntPtr old = EnterPerMonitorDpi();
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    if (!IsCandidate(h, self)) return true;
                    string dev = MonitorDevice(h);
                    if (dev == null) return true;
                    if (device != null && !string.Equals(dev, device, StringComparison.OrdinalIgnoreCase)) return true;
                    if (ignored.Count > 0)
                    {
                        uint wpid;
                        Native.GetWindowThreadProcessId(h, out wpid);
                        bool skip;
                        if (!skipPid.TryGetValue(wpid, out skip))
                        {
                            skip = ignored.Contains(AppName(wpid));
                            skipPid[wpid] = skip;
                        }
                        if (skip) return true;
                    }
                    WinRec r = new WinRec();
                    r.Hwnd = h;
                    r.Device = dev;
                    Native.GetWindowThreadProcessId(h, out r.Pid);
                    r.Maximized = Native.IsZoomed(h);
                    Native.GetWindowRect(h, out r.Rect);
                    list.Add(r);
                    return true;
                }, IntPtr.Zero);
            }
            finally { LeaveDpi(old); }
            return list;
        }

        // Returns how many windows were moved. Skips windows that closed, or that the user minimized or maximized since,
        // and windows of ignored programs.
        public static int Restore(List<WinRec> list)
        {
            return Restore(list, null);
        }

        // movedSet (optional) collects the handles of the windows that were moved.
        public static int Restore(List<WinRec> list, HashSet<IntPtr> movedSet)
        {
            int moved = 0;
            List<string> ignored = IgnoredApps;
            IntPtr old = EnterPerMonitorDpi();
            try
            {
                foreach (WinRec r in list)
                {
                    uint pid;
                    if (!Native.IsWindow(r.Hwnd)) continue;
                    Native.GetWindowThreadProcessId(r.Hwnd, out pid);
                    if (pid != r.Pid || Native.IsIconic(r.Hwnd)) continue;
                    if (ignored.Count > 0 && ignored.Contains(AppName(pid))) continue;
                    int before = moved;

                    if (r.Maximized)
                    {
                        // Windows already re-maximizes it to the new size; only fix it if it ended up on another screen.
                        string dev = MonitorDevice(r.Hwnd);
                        if (string.Equals(dev, r.Device, StringComparison.OrdinalIgnoreCase)) continue;
                        Native.ShowWindow(r.Hwnd, Native.SW_RESTORE);
                        Native.SetWindowPos(r.Hwnd, IntPtr.Zero, r.Rect.Left + 40, r.Rect.Top + 40, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
                        Native.ShowWindow(r.Hwnd, Native.SW_MAXIMIZE);
                        moved++;
                    }
                    else
                    {
                        if (Native.IsZoomed(r.Hwnd)) continue;
                        Native.RECT now;
                        Native.GetWindowRect(r.Hwnd, out now);
                        if (now.Left == r.Rect.Left && now.Top == r.Rect.Top &&
                            now.Right == r.Rect.Right && now.Bottom == r.Rect.Bottom) continue;
                        if (Native.SetWindowPos(r.Hwnd, IntPtr.Zero, r.Rect.Left, r.Rect.Top,
                                r.Rect.Right - r.Rect.Left, r.Rect.Bottom - r.Rect.Top,
                                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER))
                            moved++;
                    }
                    if (movedSet != null && moved > before) movedSet.Add(r.Hwnd);
                }
            }
            finally { LeaveDpi(old); }
            return moved;
        }

        // Programs that have windows open right now (for the ignore list), sorted, ignored ones included.
        public static List<string> OpenApps()
        {
            List<string> apps = new List<string>();
            foreach (WinRec r in Capture(null, false))
            {
                string n = AppName(r.Pid);
                if (n.Length > 0 && !apps.Contains(n)) apps.Add(n);
            }
            apps.Sort(StringComparer.OrdinalIgnoreCase);
            return apps;
        }

        // Order-independent fingerprint of a layout, to tell whether it changed since the last save.
        public static string Signature(List<WinRec> list)
        {
            List<string> parts = new List<string>();
            foreach (WinRec r in list)
                parts.Add(string.Join(",", new string[] { r.Hwnd.ToInt64().ToString(), r.Maximized ? "1" : "0",
                    r.Rect.Left.ToString(), r.Rect.Top.ToString(), r.Rect.Right.ToString(), r.Rect.Bottom.ToString() }));
            parts.Sort(StringComparer.Ordinal);
            return string.Join(";", parts.ToArray());
        }

        // Windows rearranges windows a moment after a mode change, so restore after it has settled (twice, to be sure).
        public static void ScheduleRestore(List<WinRec> list)
        {
            if (list == null || list.Count == 0) return;
            foreach (int delay in new int[] { 600, 1500 })
            {
                Timer t = new Timer();
                t.Interval = delay;
                t.Tick += delegate
                {
                    t.Stop();
                    pending.Remove(t);
                    t.Dispose();
                    try { Restore(list); } catch { }
                };
                pending.Add(t);
                t.Start();
            }
        }

        // For short-lived processes (--toggle): keep pumping messages until scheduled restores have run.
        public static void WaitForPending()
        {
            DateTime until = DateTime.Now.AddSeconds(3);
            while (pending.Count > 0 && DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(20);
            }
        }

        public static List<WinRec> Load(string key)
        {
            List<WinRec> list = new List<WinRec>();
            try
            {
                if (string.IsNullOrEmpty(key) || !File.Exists(FilePath)) return list;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    WinRec r = Parse(line);
                    if (r != null && line.StartsWith(key + "\t", StringComparison.OrdinalIgnoreCase)) list.Add(r);
                }
            }
            catch { }
            return list;
        }

        // Replaces the layout for key, and drops entries of windows that no longer exist
        // (and lines in the pre-1.7 format, which was keyed per display and orientation).
        public static void Store(string key, List<WinRec> list)
        {
            if (string.IsNullOrEmpty(key)) return;
            try
            {
                List<string> lines = new List<string>();
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        WinRec r = Parse(line);
                        if (r == null || line.StartsWith(key + "\t", StringComparison.OrdinalIgnoreCase)) continue;
                        if (Native.IsWindow(r.Hwnd)) lines.Add(line);
                    }
                foreach (WinRec r in list)
                    lines.Add(string.Join("\t", new string[] {
                        key, r.Device ?? "", r.Hwnd.ToInt64().ToString(), r.Pid.ToString(), r.Maximized ? "1" : "0",
                        r.Rect.Left.ToString(), r.Rect.Top.ToString(), r.Rect.Right.ToString(), r.Rect.Bottom.ToString() }));
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch { }
        }

        // Line: setupKey \t device \t hwnd \t pid \t maximized \t left \t top \t right \t bottom
        static WinRec Parse(string line)
        {
            string[] p = line.Split('\t');
            if (p.Length != 9) return null;
            try
            {
                WinRec r = new WinRec();
                r.Device = p[1];
                r.Hwnd = new IntPtr(long.Parse(p[2]));
                r.Pid = uint.Parse(p[3]);
                r.Maximized = p[4] == "1";
                r.Rect.Left = int.Parse(p[5]);
                r.Rect.Top = int.Parse(p[6]);
                r.Rect.Right = int.Parse(p[7]);
                r.Rect.Bottom = int.Parse(p[8]);
                return r;
            }
            catch { return null; }
        }
    }

    // Keeps a recent window layout for the current monitor setup and puts it back after sleep, docking/undocking or
    // monitors being plugged in or out ("Restore windows after sleep or monitor changes"). Runs only in the tray app;
    // MainForm forwards WM_DISPLAYCHANGE and WM_POWERBROADCAST.
    //
    // Saving: every PollMs the layout is captured. It is saved for the current setup only once it has stayed the same
    // for StableTicks polls and no display or power event happened in the last QuietMs, so a layout that Windows has
    // just scrambled is never saved over a good one. The file is written only when the layout changed.
    // Restoring: each display/power event restarts a SettleMs timer; when events stop, the saved layout for the setup
    // that is connected now is restored (and again a moment later, because Windows sometimes moves windows late).
    static class LayoutKeeper
    {
        const int PollMs = 5000, StableTicks = 3, QuietMs = 10000, SettleMs = 2000, SecondPassMs = 1500;

        static Timer poll, settle;
        static Action<int> report;
        static DateTime lastEvent = DateTime.MinValue;
        static string candidateKey, candidateSig, lastWritten;
        static int stableCount;
        static int suspended;
        static bool sleeping;

        public static bool Enabled
        {
            get { return Prefs.GetInt("AutoRestore", 1) == 1; }
            set { Prefs.SetInt("AutoRestore", value ? 1 : 0); }
        }

        // onRestored(n): called after an automatic restore that moved n > 0 windows.
        public static void Start(Action<int> onRestored)
        {
            if (poll != null) return;
            report = onRestored;
            poll = new Timer();
            poll.Interval = PollMs;
            poll.Tick += delegate { Tick(); };
            poll.Start();
            settle = new Timer();
            settle.Interval = SettleMs;
            settle.Tick += delegate { settle.Stop(); AutoRestore(); };
        }

        // While PivotKey itself changes a display (rotate + confirm), it handles the windows; the keeper stands aside.
        public static void Suspend()
        {
            suspended++;
            if (settle != null) settle.Stop();
        }

        public static void Resume()
        {
            if (suspended > 0) suspended--;
            MarkEvent();
            if (settle != null) settle.Stop();   // the rotation path has already restored the windows
        }

        static void MarkEvent()
        {
            lastEvent = DateTime.Now;
            candidateKey = null;
            candidateSig = null;
            stableCount = 0;
        }

        public static void OnDisplayChange()
        {
            MarkEvent();
            if (suspended > 0 || settle == null) return;
            settle.Stop();
            settle.Start();
        }

        public static void OnSuspend()
        {
            sleeping = true;
            MarkEvent();
            if (settle != null) settle.Stop();
        }

        public static void OnResume()
        {
            sleeping = false;
            OnDisplayChange();
        }

        static void Tick()
        {
            if (!Enabled || suspended > 0 || sleeping) return;
            if ((DateTime.Now - lastEvent).TotalMilliseconds < QuietMs) return;
            try
            {
                string key = Displays.SetupKey();
                if (key.Length == 0) return;
                List<WinRec> list = WindowLayout.Capture(null);
                string sig = WindowLayout.Signature(list);
                if (key == candidateKey && sig == candidateSig) stableCount++;
                else { candidateKey = key; candidateSig = sig; stableCount = 1; }

                string full = key + "\n" + sig;
                if (stableCount >= StableTicks && full != lastWritten && list.Count > 0)
                {
                    WindowLayout.Store(key, list);
                    lastWritten = full;
                }
            }
            catch { }
        }

        static void AutoRestore()
        {
            if (!Enabled || suspended > 0) return;
            // Nothing happens if no layout is saved for this setup yet.
            RestoreSaved(true, delegate(int moved) { if (moved > 0 && report != null) report(moved); });
        }

        // "Restore window layout" (hotkey / tray / dialog). done(n): n windows moved, or -1 if no layout is saved yet.
        public static void RestoreNow(Action<int> done)
        {
            int n = RestoreSaved(false, done);
            if (n < 0 && done != null) done(-1);
        }

        // Restores the saved layout for the current setup. Returns -1 if there is none, else 0 (result comes via done).
        static int RestoreSaved(bool twice, Action<int> done)
        {
            List<WinRec> saved;
            try { saved = WindowLayout.Load(Displays.SetupKey()); }
            catch { saved = new List<WinRec>(); }
            if (saved.Count == 0) return -1;

            HashSet<IntPtr> moved = new HashSet<IntPtr>();
            try { WindowLayout.Restore(saved, moved); } catch { }
            MarkEvent();   // let the restored layout settle before it is saved again
            if (!twice)
            {
                if (done != null) done(moved.Count);
                return 0;
            }
            Timer again = new Timer();
            again.Interval = SecondPassMs;
            again.Tick += delegate
            {
                again.Stop();
                again.Dispose();
                try { WindowLayout.Restore(saved, moved); } catch { }
                MarkEvent();
                if (done != null) done(moved.Count);
            };
            again.Start();
            return 0;
        }
    }

    static class Displays
    {
        public static List<DisplayInfo> GetAll()
        {
            Dictionary<string, string> connections = GetConnections();
            List<DisplayInfo> list = new List<DisplayInfo>();

            for (uint i = 0; ; i++)
            {
                Native.DISPLAY_DEVICE d = Native.NewDisplayDevice();
                if (!Native.EnumDisplayDevices(null, i, ref d, 0)) break;
                if ((d.StateFlags & Native.ATTACHED_TO_DESKTOP) == 0) continue;

                Native.DEVMODE dm = Native.NewDevMode();
                Native.EnumDisplaySettings(d.DeviceName, Native.ENUM_CURRENT_SETTINGS, ref dm);

                DisplayInfo info = new DisplayInfo();
                info.DeviceName = d.DeviceName;
                info.Primary = (d.StateFlags & Native.PRIMARY_DEVICE) != 0;
                info.Width = dm.dmPelsWidth;
                info.Height = dm.dmPelsHeight;
                info.Orientation = dm.dmDisplayOrientation;
                info.MonitorName = "";
                info.Connection = "Unknown";

                Native.DISPLAY_DEVICE m = Native.NewDisplayDevice();
                if (Native.EnumDisplayDevices(d.DeviceName, 0, ref m, Native.EDD_GET_DEVICE_INTERFACE_NAME))
                {
                    info.MonitorName = m.DeviceString;
                    // "\\?\DISPLAY#BOE0812#4&1234&0&UID1#{guid}" -> "DISPLAY\BOE0812\4&1234&0&UID1"
                    string id = (m.DeviceID ?? "").Replace(@"\\?\", "");
                    string[] parts = id.Split('#');
                    if (parts.Length >= 3)
                    {
                        string key = string.Join(@"\", parts, 0, 3).ToUpperInvariant();
                        string conn;
                        if (connections.TryGetValue(key, out conn)) info.Connection = conn;
                    }
                }
                list.Add(info);
            }
            return list;
        }

        // Identifies the current monitor setup: which monitors are attached, where, at what size and rotation.
        // Fast (no WMI), so it can run every few seconds. Empty when no display is attached.
        // Example: "DISPLAY\BOE0812\4&1A2B&0&UID1@0,0,1920x1080,0|DISPLAY\GSM5B7F\4&1A2B&0&UID2@1920,0,1200x1920,1"
        public static string SetupKey()
        {
            List<string> parts = new List<string>();
            for (uint i = 0; ; i++)
            {
                Native.DISPLAY_DEVICE d = Native.NewDisplayDevice();
                if (!Native.EnumDisplayDevices(null, i, ref d, 0)) break;
                if ((d.StateFlags & Native.ATTACHED_TO_DESKTOP) == 0) continue;

                Native.DEVMODE dm = Native.NewDevMode();
                Native.EnumDisplaySettings(d.DeviceName, Native.ENUM_CURRENT_SETTINGS, ref dm);

                string id = d.DeviceName.ToUpperInvariant();   // fallback if the monitor has no interface name
                Native.DISPLAY_DEVICE m = Native.NewDisplayDevice();
                if (Native.EnumDisplayDevices(d.DeviceName, 0, ref m, Native.EDD_GET_DEVICE_INTERFACE_NAME))
                {
                    string[] p = (m.DeviceID ?? "").Replace(@"\\?\", "").Split('#');
                    if (p.Length >= 3) id = string.Join(@"\", p, 0, 3).ToUpperInvariant();
                }
                parts.Add(string.Format("{0}@{1},{2},{3}x{4},{5}", id, dm.dmPositionX, dm.dmPositionY,
                    dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayOrientation));
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join("|", parts.ToArray());
        }

        static Dictionary<string, string> GetConnections()
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi",
                    "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams"))
                {
                    foreach (ManagementBaseObject o in s.Get())
                    {
                        uint tech = Convert.ToUInt32(o["VideoOutputTechnology"]);
                        string type;
                        switch (tech)
                        {
                            case 0: type = "VGA"; break;
                            case 4: type = "DVI"; break;
                            case 5: type = "HDMI"; break;
                            case 10: type = "DisplayPort"; break;
                            case 6: case 11: case 13: case 0x80000000: type = "Internal"; break;
                            default: type = "Other"; break;
                        }
                        string key = Regex.Replace((string)o["InstanceName"], @"_\d+$", "").ToUpperInvariant();
                        map[key] = type;
                    }
                }
            }
            catch { /* WMI unavailable: connection types stay "Unknown" */ }
            return map;
        }

        // HDMI first, then any other external screen, then any non-main screen, then anything.
        public static DisplayInfo PickDefault(List<DisplayInfo> list)
        {
            foreach (DisplayInfo d in list) if (d.Connection == "HDMI") return d;
            foreach (DisplayInfo d in list) if (d.Connection != "Internal" && d.Connection != "Unknown") return d;
            foreach (DisplayInfo d in list) if (!d.Primary) return d;
            return list.Count > 0 ? list[0] : null;
        }

        public static int CurrentOrientation(string deviceName)
        {
            Native.DEVMODE dm = Native.NewDevMode();
            if (!Native.EnumDisplaySettings(deviceName, Native.ENUM_CURRENT_SETTINGS, ref dm))
                throw new InvalidOperationException("Could not read the settings of " + deviceName + ".");
            return dm.dmDisplayOrientation;
        }

        // orientation: 0 = 0deg, 1 = 90deg, 2 = 180deg, 3 = 270deg
        public static void SetOrientation(string deviceName, int orientation)
        {
            Native.DEVMODE dm = Native.NewDevMode();
            if (!Native.EnumDisplaySettings(deviceName, Native.ENUM_CURRENT_SETTINGS, ref dm))
                throw new InvalidOperationException("Could not read the settings of " + deviceName + ".");

            if ((dm.dmDisplayOrientation % 2) != (orientation % 2))
            {
                int w = dm.dmPelsWidth;
                dm.dmPelsWidth = dm.dmPelsHeight;
                dm.dmPelsHeight = w;
            }
            dm.dmDisplayOrientation = orientation;
            dm.dmFields = Native.DM_DISPLAYORIENTATION | Native.DM_PELSWIDTH | Native.DM_PELSHEIGHT;

            int rc = Native.ChangeDisplaySettingsEx(deviceName, ref dm, IntPtr.Zero, Native.CDS_UPDATEREGISTRY, IntPtr.Zero);
            switch (rc)
            {
                case 0: return;
                case 1: throw new InvalidOperationException("Windows says a restart is required for this change.");
                case -1: throw new InvalidOperationException("The display driver rejected the change.");
                case -2: throw new InvalidOperationException("This display mode is not supported.");
                case -3: throw new InvalidOperationException("Could not save the settings to the registry.");
                default: throw new InvalidOperationException("Changing the display failed (code " + rc + ").");
            }
        }

        // Applies the change, asks for confirmation, reverts if not confirmed.
        // Returns false only when the change was made and then reverted.
        public static bool ChangeWithConfirm(IWin32Window owner, string deviceName, int orientation, int timeoutSeconds)
        {
            int original = CurrentOrientation(deviceName);
            if (original == orientation) return true;

            // The automatic keeper (tray app) stands aside: this path handles the windows itself.
            LayoutKeeper.Suspend();
            try
            {
                // Remember the whole desktop's layout for the current monitor setup before Windows rearranges it.
                bool remember = WindowLayout.Enabled;
                List<WinRec> before = null;
                if (remember)
                {
                    try
                    {
                        before = WindowLayout.Capture(null);
                        WindowLayout.Store(SetupKey(), before);
                    }
                    catch { remember = false; }
                }

                SetOrientation(deviceName, orientation);

                bool keep;
                using (ConfirmForm c = new ConfirmForm(timeoutSeconds))
                    keep = c.ShowDialog(owner) == DialogResult.Yes;

                if (!keep)
                {
                    SetOrientation(deviceName, original);
                    if (remember) WindowLayout.ScheduleRestore(before);
                }
                else if (remember)
                {
                    // Put back the layout last used with this setup (this orientation), if there is one.
                    WindowLayout.ScheduleRestore(WindowLayout.Load(SetupKey()));
                }
                return keep;
            }
            finally
            {
                LayoutKeeper.Resume();
            }
        }
    }

    class ConfirmForm : Form
    {
        readonly Timer timer = new Timer();
        readonly Label label = new Label();
        int remaining;

        public ConfirmForm(int seconds)
        {
            remaining = seconds;
            Text = AppInfo.Name;
            if (AppInfo.Icon != null) Icon = AppInfo.Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            label.AutoSize = true;
            label.Margin = new Padding(0, 0, 0, 12);

            Button keepButton = new Button();
            keepButton.Text = "&Keep changes";
            keepButton.AutoSize = true;
            keepButton.DialogResult = DialogResult.Yes;

            Button revertButton = new Button();
            revertButton.Text = "&Revert";
            revertButton.AutoSize = true;
            revertButton.DialogResult = DialogResult.No;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Fill;
            buttons.Controls.Add(revertButton);
            buttons.Controls.Add(keepButton);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.AutoSize = true;
            layout.Padding = new Padding(16);
            layout.ColumnCount = 1;
            layout.Controls.Add(label);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            // Enter/Esc both revert; keeping requires a click or Alt+K.
            AcceptButton = revertButton;
            CancelButton = revertButton;
            ActiveControl = revertButton;

            UpdateLabel();
            timer.Interval = 1000;
            timer.Tick += delegate
            {
                remaining--;
                if (remaining <= 0) { timer.Stop(); DialogResult = DialogResult.No; }
                else UpdateLabel();
            };
            Shown += delegate { Activate(); timer.Start(); };
        }

        void UpdateLabel()
        {
            label.Text = "Keep these display settings?\n\nReverting in " + remaining + " second" + (remaining == 1 ? "" : "s") + ".";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    class AboutForm : Form
    {
        public AboutForm()
        {
            Text = "About " + AppInfo.Name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.AutoSize = true;
            layout.Padding = new Padding(16);
            layout.ColumnCount = 1;

            Label title = MakeLabel(AppInfo.Name, 0);
            title.Font = new Font(Font.FontFamily, Font.Size * 1.5f, FontStyle.Bold);
            title.Anchor = AnchorStyles.Left;

            FlowLayoutPanel header = new FlowLayoutPanel();
            header.AutoSize = true;
            header.WrapContents = false;
            header.Margin = new Padding(0, 0, 0, 4);
            if (AppInfo.Icon != null)
            {
                Icon = AppInfo.Icon;
                PictureBox logo = new PictureBox();
                logo.Image = new Icon(AppInfo.Icon, 48, 48).ToBitmap();
                logo.SizeMode = PictureBoxSizeMode.AutoSize;
                logo.Margin = new Padding(0, 0, 10, 0);
                header.Controls.Add(logo);
            }
            header.Controls.Add(title);
            layout.Controls.Add(header);
            layout.Controls.Add(MakeLabel("Version " + AppInfo.Version, 12));
            layout.Controls.Add(MakeLabel(
                "Switches a monitor between landscape and portrait, and reverts the change " +
                "automatically unless you confirm it.", 12));
            layout.Controls.Add(MakeLabel("Created by " + AppInfo.Author, 0));
            LinkLabel linkedIn = MakeLink("Connect on LinkedIn", AppInfo.LinkedIn, null);
            linkedIn.Margin = new Padding(0, 0, 0, 2);
            layout.Controls.Add(linkedIn);
            layout.Controls.Add(MakeLabel(AppInfo.Copyright, 0));
            layout.Controls.Add(MakeLabel("Released under the MIT License.", 12));

            layout.Controls.Add(MakeLabel("More from the author:", 4));
            layout.Controls.Add(MakeLink("testautomationtv.com", "Test Automation TV"));
            layout.Controls.Add(MakeLink("demo.testautomationtv.com", "free QA automation practice site"));
            layout.Controls.Add(MakeLink("findwhatismyip.com", "tools site"));

            Button ok = new Button();
            ok.Text = "OK";
            ok.AutoSize = true;
            ok.MinimumSize = new Size(90, 0);
            ok.DialogResult = DialogResult.OK;
            ok.Anchor = AnchorStyles.Right;
            ok.Margin = new Padding(0, 16, 0, 0);
            layout.Controls.Add(ok);

            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = ok;
            ActiveControl = ok;
        }

        static Label MakeLabel(string text, int bottomMargin)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(380, 0);
            l.Margin = new Padding(0, 0, 0, bottomMargin);
            return l;
        }

        LinkLabel MakeLink(string domain, string description)
        {
            return MakeLink(domain, "https://" + domain, description);
        }

        // text is the clickable part; description (optional) follows it as plain text.
        LinkLabel MakeLink(string text, string url, string description)
        {
            LinkLabel l = new LinkLabel();
            l.Text = description == null ? text : text + "  -  " + description;
            l.LinkArea = new LinkArea(0, text.Length);
            l.AutoSize = true;
            l.Margin = new Padding(12, 0, 0, 2);
            l.LinkClicked += delegate
            {
                try { Process.Start(url); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open the browser: " + ex.Message, Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            return l;
        }
    }

    // Button icons drawn in code, so they stay sharp at any DPI (size comes from the font height) and need no files.
    static class ButtonIcons
    {
        public enum Kind { Toggle, Landscape, Portrait }

        static readonly Color Accent = Color.FromArgb(0, 120, 212);
        static readonly Color ScreenFill = Color.FromArgb(204, 228, 247);

        public static Bitmap Make(Kind kind, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float s = size;
                if (kind == Kind.Landscape) Monitor(g, s, new RectangleF(s * 0.06f, s * 0.14f, s * 0.88f, s * 0.56f));
                else if (kind == Kind.Portrait) Monitor(g, s, new RectangleF(s * 0.25f, s * 0.04f, s * 0.50f, s * 0.70f));
                else RotateArrow(g, s);
            }
            return bmp;
        }

        // A screen with a neck and a foot under it.
        static void Monitor(Graphics g, float s, RectangleF screen)
        {
            float w = Math.Max(1.2f, s / 12f);
            using (Pen frame = new Pen(SystemColors.ControlText, w))
            using (SolidBrush fill = new SolidBrush(ScreenFill))
            using (Pen stand = new Pen(SystemColors.ControlText, w))
            {
                g.FillRectangle(fill, screen);
                g.DrawRectangle(frame, screen.X, screen.Y, screen.Width, screen.Height);
                float cx = screen.X + screen.Width / 2f;
                float foot = s * 0.90f;
                g.DrawLine(stand, cx, screen.Bottom, cx, foot);
                g.DrawLine(stand, cx - s * 0.17f, foot, cx + s * 0.17f, foot);
            }
        }

        // A clockwise circular arrow.
        static void RotateArrow(Graphics g, float s)
        {
            float w = Math.Max(1.5f, s / 9f);
            RectangleF ring = new RectangleF(s * 0.16f, s * 0.16f, s * 0.68f, s * 0.68f);
            const float start = 300f, sweep = 280f;   // degrees; 0 = 3 o'clock, clockwise
            using (Pen pen = new Pen(Accent, w))
            using (SolidBrush brush = new SolidBrush(Accent))
            {
                g.DrawArc(pen, ring, start, sweep);

                // Arrowhead at the end of the arc, pointing along the clockwise tangent.
                double a = (start + sweep) * Math.PI / 180.0;
                float r = ring.Width / 2f, cx = ring.X + r, cy = ring.Y + r;
                float ex = cx + r * (float)Math.Cos(a), ey = cy + r * (float)Math.Sin(a);
                float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a);     // tangent (clockwise)
                float nx = (float)Math.Cos(a), ny = (float)Math.Sin(a);      // outward normal
                float len = s * 0.26f, half = s * 0.17f;
                g.FillPolygon(brush, new PointF[] {
                    new PointF(ex + tx * len * 0.6f, ey + ty * len * 0.6f),
                    new PointF(ex - tx * len * 0.4f + nx * half, ey - ty * len * 0.4f + ny * half),
                    new PointF(ex - tx * len * 0.4f - nx * half, ey - ty * len * 0.4f - ny * half) });
            }
        }
    }

    // Help > How to use: a readable overview of every feature. Shown once automatically on first start.
    class GuideForm : Form
    {
        readonly RichTextBox box = new RichTextBox();
        readonly Font bodyFont, headingFont, titleFont, codeFont;

        public GuideForm(Keys[] hotkeys)
        {
            Text = "How to use " + AppInfo.Name;
            if (AppInfo.Icon != null) Icon = AppInfo.Icon;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(640, 660);
            MinimumSize = new Size(420, 360);

            bodyFont = new Font(Font.FontFamily, Font.Size + 0.5f);
            headingFont = new Font(Font.FontFamily, Font.Size * 1.3f, FontStyle.Bold);
            titleFont = new Font(Font.FontFamily, Font.Size * 1.7f, FontStyle.Bold);
            codeFont = new Font(FontFamily.GenericMonospace, Font.Size);

            box.Dock = DockStyle.Fill;
            box.ReadOnly = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = SystemColors.Window;
            box.DetectUrls = false;
            box.TabStop = false;

            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.Padding = new Padding(20, 16, 12, 8);
            page.BackColor = SystemColors.Window;
            page.Controls.Add(box);

            Button close = new Button();
            close.Text = "Close";
            close.AutoSize = true;
            close.MinimumSize = new Size(90, 0);
            close.Click += delegate { Close(); };

            CheckBox onStart = new CheckBox();
            onStart.Text = "&Always open on start";
            onStart.AutoSize = true;
            onStart.Anchor = AnchorStyles.Left;
            onStart.Checked = Prefs.GetInt("GuideOnStart", 0) != 0;
            onStart.CheckedChanged += delegate { Prefs.SetInt("GuideOnStart", onStart.Checked ? 1 : 0); };

            close.Anchor = AnchorStyles.Right;

            TableLayoutPanel bottom = new TableLayoutPanel();
            bottom.Dock = DockStyle.Bottom;
            bottom.AutoSize = true;
            bottom.ColumnCount = 2;
            bottom.RowCount = 1;
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Padding = new Padding(12, 8, 8, 8);
            bottom.Controls.Add(onStart, 0, 0);
            bottom.Controls.Add(close, 1, 0);

            Controls.Add(page);
            Controls.Add(bottom);
            AcceptButton = close;
            CancelButton = close;
            ActiveControl = close;

            Build(hotkeys);
            box.SelectionStart = 0;
        }

        void Add(string text, Font font, bool bullet, int spaceAfter)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionFont = font;
            box.SelectionBullet = bullet;
            box.SelectionIndent = bullet ? 10 : 0;
            box.SelectionHangingIndent = bullet ? 14 : 0;
            box.SelectedText = text + "\n" + new string('\n', spaceAfter);
        }

        void Title(string t) { Add(t, titleFont, false, 1); }
        void Heading(string t) { Add(t, headingFont, false, 0); }
        void Para(string t) { Add(t, bodyFont, false, 1); }
        void Bullet(string t) { Add(t, bodyFont, true, 0); }
        void EndList() { Add("", bodyFont, false, 0); }
        void Code(string t) { Add(t, codeFont, false, 0); }

        void Build(Keys[] hotkeys)
        {
            Title("How to use " + AppInfo.Name);
            Para(AppInfo.Name + " turns a screen between landscape (wide) and portrait (tall) with one click or one " +
                 "key press. Every change has to be confirmed, so you can never get stuck with an unreadable screen.");

            Heading("1. Quick start");
            Bullet("Pick the screen in the Display list. Your HDMI or external screen is chosen for you.");
            Bullet("Click Toggle (or Landscape / Portrait).");
            Bullet("Click Keep changes in the box that appears. If you do nothing, the screen switches back by itself.");
            EndList();

            Heading("2. Keyboard shortcuts");
            Para("They work in any program while " + AppInfo.Name + " is running, even when its window is closed:");
            for (int i = 0; i < Hotkeys.Names.Length; i++)
                Bullet((hotkeys[i] == Keys.None ? "(not set)" : Hotkeys.Format(hotkeys[i])) + "   -   " + Hotkeys.Names[i]);
            EndList();
            Para("Change them in Settings > Keyboard shortcuts. If another program already uses one, you will be told.");

            Heading("3. The safety countdown");
            Bullet("After every change a box asks: Keep these display settings?");
            Bullet("Only Keep changes (click it, or press Alt+K) keeps the change.");
            Bullet("Revert, Enter, Esc, closing the box, or waiting for the countdown all switch back.");
            Bullet("Set how long the countdown lasts in Settings > Confirmation timeout.");
            EndList();

            Heading("4. Your windows stay where you put them");
            Para("Windows moves your windows around when a screen rotates, after sleep, and when you dock, undock or " +
                 "plug a screen in or out. " + AppInfo.Name + " remembers where they were for each monitor setup " +
                 "(which screens are connected, and how they are turned) and puts them back.");
            Bullet("Rotating: each orientation keeps its own layout. If a change is reverted, every window returns " +
                   "exactly where it was.");
            Bullet("Sleep and monitor changes: a moment after the change, windows go back and a note near the tray " +
                   "says how many were moved.");
            Bullet("A layout is saved once your windows have stayed put for about 15 seconds.");
            Bullet("Restore window layout (shortcut, tray menu, or Settings > Window layouts) puts them back on demand.");
            Bullet("Only windows that are still open are moved. Programs you close and reopen start where they like.");
            Bullet("Windows of programs running as administrator can't be moved. To keep " + AppInfo.Name + " away " +
                   "from a program, add it in Settings > Window layouts.");
            EndList();

            Heading("5. The tray icon");
            Bullet("Closing the window keeps " + AppInfo.Name + " running in the tray (next to the clock; it may be " +
                   "hidden under the ^ arrow), so the shortcuts keep working.");
            Bullet("Right-click the tray icon to rotate, restore the window layout, open this guide, open the window, " +
                   "or Exit.");
            Bullet("Double-click the tray icon to open the window.");
            Bullet("Right-click the " + AppInfo.Name + " button on the taskbar and choose Minimize to tray or Exit.");
            Bullet("Want the close button to quit instead? Untick Settings > Keep running in the tray when closed.");
            EndList();

            Heading("6. Settings menu");
            Bullet("Portrait is flipped - rotate 270 degrees instead of 90, for monitors that turn the other way.");
            Bullet("Confirmation timeout - how many seconds the countdown lasts.");
            Bullet("Keyboard shortcuts - change or clear the shortcuts.");
            Bullet("Restore window positions after rotating - see section 4.");
            Bullet("Restore windows after sleep or monitor changes - see section 4.");
            Bullet("Window layouts - programs whose windows are never moved, and Restore now.");
            Bullet("Start with Windows - starts hidden in the tray when you sign in.");
            Bullet("Keep running in the tray when closed - see section 5.");
            Bullet("Exit - quits " + AppInfo.Name + " completely.");
            EndList();

            Heading("7. Troubleshooting");
            Bullet("Only one screen in the list? Press Win+P and choose Extend. Rotating one screen needs extended mode.");
            Bullet("Portrait comes out upside down? Tick Portrait is flipped. If the screen is already in portrait, " +
                   "PivotKey asks whether to turn it over now (and then whether to keep it), or only save the setting.");
            Bullet("A shortcut does nothing? Another program (often graphics driver software) may use it. Pick a " +
                   "different one in Settings > Keyboard shortcuts.");
            Bullet("Can't update or delete PivotKey.exe (\"file in use\")? It is still running in the tray. " +
                   "Right-click the tray icon and choose Exit first.");
            EndList();

            Heading("8. Command line (advanced)");
            Para("Useful for desktop shortcuts, scripts and Task Scheduler:");
            Code("PivotKey.exe --tray      start hidden in the tray");
            Code("PivotKey.exe --hide      send the running copy to the tray");
            Code("PivotKey.exe --exit      quit the running copy");
            Code("PivotKey.exe --toggle    toggle once, confirm, then exit");
            Code("  options: --flipped  --timeout N  --display \\\\.\\DISPLAY2");
            Add("", bodyFont, false, 1);

            Para("Tick Always open on start below to see this guide every time the window opens. You can always " +
                 "open it from Help > How to use (F1) or the tray icon.");
            Para("Version " + AppInfo.Version + "  -  " + AppInfo.Copyright + ". See Help > About for more.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                bodyFont.Dispose(); headingFont.Dispose(); titleFont.Dispose(); codeFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    class MainForm : Form
    {
        const string RegKey = Prefs.Key;
        public const int DefaultTimeout = 15;
        static readonly int[] TimeoutChoices = { 10, 15, 30, 60 };

        readonly ComboBox displayBox = new ComboBox();
        readonly CheckBox flippedBox = new CheckBox();
        readonly Label status = new Label();
        readonly ToolStripMenuItem flippedMenu = new ToolStripMenuItem();
        readonly List<ToolStripMenuItem> timeoutItems = new List<ToolStripMenuItem>();
        readonly NotifyIcon tray = new NotifyIcon();
        Keys[] hotkeys = Hotkeys.Load();
        string[] failedHotkeys = new string[0];
        int timeout;
        bool busy;
        bool startHidden;
        bool exiting;
        bool trayHintShown;

        public MainForm(int timeoutSeconds, bool hidden)
        {
            timeout = timeoutSeconds;
            startHidden = hidden;
            Text = AppInfo.Name;
            if (AppInfo.Icon != null) Icon = AppInfo.Icon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            Label displayLabel = new Label();
            displayLabel.Text = "Display:";
            displayLabel.AutoSize = true;

            displayBox.DropDownStyle = ComboBoxStyle.DropDownList;
            displayBox.Width = 420;
            displayBox.Margin = new Padding(0, 4, 0, 8);

            flippedBox.Text = "Portrait is flipped (rotate 270\u00B0 instead of 90\u00B0)";
            flippedBox.AutoSize = true;
            flippedBox.Checked = LoadFlipped();
            flippedBox.CheckedChanged += delegate
            {
                flippedMenu.Checked = flippedBox.Checked;
                SaveFlipped(flippedBox.Checked);
                // Already in portrait: switch between 90 and 270 now (with the usual confirm countdown).
                // After the click has finished, so the checkbox and menu show the new state first.
                if (!syncingFlipped) BeginInvoke(new MethodInvoker(ApplyFlippedNow));
            };

            Button toggleButton = MakeButton("&Toggle", ButtonIcons.Kind.Toggle, delegate { Apply(-1, false); });
            Button landscapeButton = MakeButton("&Landscape", ButtonIcons.Kind.Landscape, delegate { Apply(0, false); });
            Button portraitButton = MakeButton("&Portrait", ButtonIcons.Kind.Portrait, delegate { Apply(PortraitValue(), false); });

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.Margin = new Padding(0, 12, 0, 8);
            buttons.Controls.Add(toggleButton);
            buttons.Controls.Add(landscapeButton);
            buttons.Controls.Add(portraitButton);

            status.AutoSize = true;
            status.ForeColor = SystemColors.GrayText;

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.AutoSize = true;
            layout.Padding = new Padding(16);
            layout.ColumnCount = 1;
            layout.Controls.Add(displayLabel);
            layout.Controls.Add(displayBox);
            layout.Controls.Add(flippedBox);
            layout.Controls.Add(buttons);
            layout.Controls.Add(status);
            layout.Margin = new Padding(0);

            MenuStrip menu = BuildMenu();
            menu.Dock = DockStyle.Fill;
            menu.Margin = new Padding(0);

            // The menu sits in its own row so the auto-sized form leaves room for it.
            TableLayoutPanel root = new TableLayoutPanel();
            root.AutoSize = true;
            root.ColumnCount = 1;
            root.Margin = new Padding(0);
            root.Controls.Add(menu);
            root.Controls.Add(layout);
            Controls.Add(root);
            MainMenuStrip = menu;

            AcceptButton = toggleButton;
            Activated += delegate { if (!busy) RefreshDisplays(); };

            SetupTray();
            LayoutKeeper.Start(ShowAutoRestored);

            // Open the guide the first time the window is ever shown, or every start if "Always open on start" is ticked.
            Shown += delegate
            {
                bool first = Prefs.GetInt("GuideShown", 0) == 0;
                if (!first && Prefs.GetInt("GuideOnStart", 0) == 0) return;
                Prefs.SetInt("GuideShown", 1);
                BeginInvoke(new MethodInvoker(ShowGuide));
            };
            // Keep the Run entry pointing at this exe if it was moved (the packaged startup task needs no refresh).
            if (!Package.IsPackaged && Prefs.StartWithWindows) Prefs.StartWithWindows = true;
        }

        void SetupTray()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("&Toggle", null, delegate { RunAction(0); });
            m.Items.Add("&Landscape", null, delegate { RunAction(1); });
            m.Items.Add("&Portrait", null, delegate { Apply(PortraitValue(), true); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("&Restore window layout", null, delegate { RunAction(Hotkeys.RestoreAction); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("&How to use...", null, delegate { ShowGuide(); });
            ToolStripItem open = m.Items.Add("&Open " + AppInfo.Name, null, delegate { ShowFromTray(); });
            open.Font = new Font(open.Font, FontStyle.Bold);
            m.Items.Add("E&xit", null, delegate { ExitApp(); });

            tray.Icon = AppInfo.Icon ?? SystemIcons.Application;
            tray.Text = AppInfo.Name;
            tray.ContextMenuStrip = m;
            tray.DoubleClick += delegate { ShowFromTray(); };
            tray.Visible = true;
        }

        GuideForm guide;

        // Non-modal, so the guide can stay open next to the app. Only one copy at a time.
        void ShowGuide()
        {
            if (guide == null || guide.IsDisposed)
            {
                guide = new GuideForm(hotkeys);
                guide.Show();
            }
            if (guide.WindowState == FormWindowState.Minimized) guide.WindowState = FormWindowState.Normal;
            guide.Activate();
        }

        // A second launch of the exe while this copy runs in the tray counts as a start for "Always open on start".
        public void ShowFromLaunch()
        {
            ShowFromTray();
            if (Prefs.GetInt("GuideOnStart", 0) != 0) ShowGuide();
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        public void ExitApp()
        {
            if (busy) return;   // A keep/revert countdown is open: never quit before it has reverted or been kept.
            exiting = true;
            Close();
        }

        // Taskbar jump list "Minimize to tray": hide the window (and the guide) but keep running.
        public void HideToTray()
        {
            if (guide != null && !guide.IsDisposed) guide.Close();
            Hide();
            ShowTrayHint();
        }

        void ShowTrayHint()
        {
            if (trayHintShown) return;
            trayHintShown = true;
            tray.ShowBalloonTip(5000, AppInfo.Name,
                "Still running in the tray, so the keyboard shortcuts keep working. " +
                "Right-click the tray icon to exit.", ToolTipIcon.Info);
        }

        // Started with --tray: create the window handle (needed for hotkeys) but stay hidden.
        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotkeys(true);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterHotkeys();
            base.OnHandleDestroyed(e);
        }

        void RegisterHotkeys(bool announceFailures)
        {
            UnregisterHotkeys();
            List<string> failed = new List<string>();
            for (int i = 0; i < hotkeys.Length; i++)
                if (hotkeys[i] != Keys.None && !Hotkeys.Register(Handle, i + 1, hotkeys[i]))
                    failed.Add(Hotkeys.Format(hotkeys[i]));
            failedHotkeys = failed.ToArray();
            UpdateStatus();

            if (announceFailures && failed.Count > 0)
                tray.ShowBalloonTip(8000, AppInfo.Name,
                    string.Join(", ", failedHotkeys) + (failed.Count == 1 ? " is" : " are") +
                    " already used by another program. Change it in Settings > Keyboard shortcuts.",
                    ToolTipIcon.Warning);
        }

        void UnregisterHotkeys()
        {
            if (!IsHandleCreated) return;
            for (int i = 0; i < hotkeys.Length; i++) Native.UnregisterHotKey(Handle, i + 1);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id >= 1 && id <= hotkeys.Length) RunAction(id - 1);
                return;
            }
            // Monitor changes and sleep/wake drive the automatic window layout restore.
            if (m.Msg == Native.WM_DISPLAYCHANGE) LayoutKeeper.OnDisplayChange();
            else if (m.Msg == Native.WM_POWERBROADCAST)
            {
                int ev = m.WParam.ToInt32();
                if (ev == Native.PBT_APMSUSPEND) LayoutKeeper.OnSuspend();
                else if (ev == Native.PBT_APMRESUMEAUTOMATIC || ev == Native.PBT_APMRESUMESUSPEND) LayoutKeeper.OnResume();
            }
            base.WndProc(ref m);
        }

        // Action index as in Hotkeys.Names. Re-reads the displays first: the window may be hidden.
        void RunAction(int action)
        {
            if (busy) return;
            if (action == Hotkeys.RestoreAction) { RestoreLayoutNow(); return; }
            RefreshDisplays();
            Apply(Hotkeys.Orientations[action], true);
        }

        // "Restore window layout": put windows back where they were last saved for this monitor setup.
        void RestoreLayoutNow()
        {
            LayoutKeeper.RestoreNow(delegate(int moved)
            {
                string text = moved < 0
                    ? "No window layout is saved for this monitor setup yet. Windows that stay put for about " +
                      "15 seconds are saved automatically."
                    : moved == 0 ? "Windows are already where they were saved."
                    : "Restored " + moved + " window" + (moved == 1 ? "" : "s") + ".";
                tray.ShowBalloonTip(4000, AppInfo.Name, text, ToolTipIcon.Info);
            });
        }

        void ShowAutoRestored(int moved)
        {
            tray.ShowBalloonTip(4000, AppInfo.Name, "Restored " + moved + " window" + (moved == 1 ? "" : "s") +
                " for this monitor setup.", ToolTipIcon.Info);
        }

        void EditLayouts()
        {
            using (LayoutsForm f = new LayoutsForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK) WindowLayout.IgnoredApps = f.Ignored;
                if (f.RestoreRequested) RestoreLayoutNow();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && Prefs.KeepInTray)
            {
                e.Cancel = true;
                Hide();
                ShowTrayHint();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        void EditHotkeys()
        {
            // Release our shortcuts while editing, so pressing them records them instead of rotating.
            UnregisterHotkeys();
            using (HotkeysForm f = new HotkeysForm(hotkeys, failedHotkeys))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    hotkeys = f.Values;
                    Hotkeys.Save(hotkeys);
                }
            }
            RegisterHotkeys(false);
            if (failedHotkeys.Length > 0)
                MessageBox.Show(this, string.Join(", ", failedHotkeys) +
                    " could not be registered because another program already uses it.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        string hotkeyStatus = "";
        string displayStatus = "";

        void UpdateStatus()
        {
            hotkeyStatus = failedHotkeys.Length == 0 ? "" :
                "Shortcut not available: " + string.Join(", ", failedHotkeys) + " (see Settings).";
            status.Text = (displayStatus + "\n" + hotkeyStatus).Trim();
        }

        MenuStrip BuildMenu()
        {
            flippedMenu.Text = "&Portrait is flipped (rotate 270\u00B0)";
            flippedMenu.CheckOnClick = true;
            flippedMenu.Checked = flippedBox.Checked;
            flippedMenu.CheckedChanged += delegate { flippedBox.Checked = flippedMenu.Checked; };

            ToolStripMenuItem timeoutMenu = new ToolStripMenuItem("Confirmation &timeout");
            foreach (int seconds in TimeoutChoices)
            {
                int s = seconds;
                ToolStripMenuItem item = new ToolStripMenuItem(s + " seconds");
                item.Click += delegate { SetTimeout(s); };
                timeoutItems.Add(item);
                timeoutMenu.DropDownItems.Add(item);
            }
            UpdateTimeoutChecks();

            ToolStripMenuItem shortcuts = new ToolStripMenuItem("&Keyboard shortcuts...");
            shortcuts.Click += delegate { EditHotkeys(); };

            ToolStripMenuItem startup = new ToolStripMenuItem("Start with &Windows");
            startup.CheckOnClick = true;
            startup.Checked = Prefs.StartWithWindows;
            bool syncingStartup = false;
            startup.CheckedChanged += delegate
            {
                if (syncingStartup) return;
                Prefs.StartWithWindows = startup.Checked;
                string problem = Prefs.StartupProblem;
                syncingStartup = true;
                startup.Checked = Prefs.StartWithWindows;
                syncingStartup = false;
                if (problem != null)
                    MessageBox.Show(this, problem, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            ToolStripMenuItem keepInTray = new ToolStripMenuItem("Keep running in the tray when &closed");
            keepInTray.CheckOnClick = true;
            keepInTray.Checked = Prefs.KeepInTray;
            keepInTray.CheckedChanged += delegate { Prefs.KeepInTray = keepInTray.Checked; };

            ToolStripMenuItem restoreWindows = new ToolStripMenuItem("&Restore window positions after rotating");
            restoreWindows.CheckOnClick = true;
            restoreWindows.Checked = WindowLayout.Enabled;
            restoreWindows.CheckedChanged += delegate { WindowLayout.Enabled = restoreWindows.Checked; };

            ToolStripMenuItem autoRestore = new ToolStripMenuItem("Restore windows after sleep or &monitor changes");
            autoRestore.CheckOnClick = true;
            autoRestore.Checked = LayoutKeeper.Enabled;
            autoRestore.CheckedChanged += delegate { LayoutKeeper.Enabled = autoRestore.Checked; };

            ToolStripMenuItem layouts = new ToolStripMenuItem("Window &layouts...");
            layouts.Click += delegate { EditLayouts(); };

            ToolStripMenuItem exit = new ToolStripMenuItem("E&xit");
            exit.Click += delegate { ExitApp(); };

            ToolStripMenuItem settings = new ToolStripMenuItem("&Settings");
            settings.DropDownItems.Add(flippedMenu);
            settings.DropDownItems.Add(timeoutMenu);
            settings.DropDownItems.Add(shortcuts);
            settings.DropDownItems.Add(new ToolStripSeparator());
            settings.DropDownItems.Add(restoreWindows);
            settings.DropDownItems.Add(autoRestore);
            settings.DropDownItems.Add(layouts);
            settings.DropDownItems.Add(new ToolStripSeparator());
            settings.DropDownItems.Add(startup);
            settings.DropDownItems.Add(keepInTray);
            settings.DropDownItems.Add(new ToolStripSeparator());
            settings.DropDownItems.Add(exit);

            ToolStripMenuItem guideItem = new ToolStripMenuItem("&How to use...");
            guideItem.ShortcutKeys = Keys.F1;
            guideItem.Click += delegate { ShowGuide(); };

            ToolStripMenuItem about = new ToolStripMenuItem("&About " + AppInfo.Name);
            about.Click += delegate
            {
                using (AboutForm f = new AboutForm()) f.ShowDialog(this);
            };

            ToolStripMenuItem help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add(guideItem);
            help.DropDownItems.Add(new ToolStripSeparator());
            help.DropDownItems.Add(about);

            MenuStrip menu = new MenuStrip();
            menu.Items.Add(settings);
            menu.Items.Add(help);
            return menu;
        }

        void SetTimeout(int seconds)
        {
            timeout = seconds;
            SaveTimeout(seconds);
            UpdateTimeoutChecks();
        }

        void UpdateTimeoutChecks()
        {
            for (int i = 0; i < timeoutItems.Count; i++)
                timeoutItems[i].Checked = TimeoutChoices[i] == timeout;
        }

        Button MakeButton(string text, ButtonIcons.Kind icon, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.MinimumSize = new Size(100, 0);
            b.Padding = new Padding(4, 2, 4, 2);
            b.Image = ButtonIcons.Make(icon, (int)Math.Round(Font.Height * 1.35));
            b.ImageAlign = ContentAlignment.MiddleLeft;
            b.TextAlign = ContentAlignment.MiddleRight;
            b.TextImageRelation = TextImageRelation.ImageBeforeText;
            b.Click += onClick;
            return b;
        }

        int PortraitValue() { return flippedBox.Checked ? 3 : 1; }

        bool syncingFlipped;

        // Called when "Portrait is flipped" changes. If the selected screen is in portrait, rotate it to the other
        // portrait now. If that is reverted, untick/tick the box again so it matches the screen.
        void ApplyFlippedNow()
        {
            if (busy) return;
            DisplayInfo d = displayBox.SelectedItem as DisplayInfo;
            if (d == null) return;
            int current;
            try { current = Displays.CurrentOrientation(d.DeviceName); }
            catch { return; }
            if (current % 2 != 1 || current == PortraitValue()) return;

            // Ask first. No = only the setting changes; it is used the next time the screen goes to portrait.
            string question = (PortraitValue() == 3
                    ? "This screen is in portrait now. Turn it over to flipped portrait (270\u00B0) now?"
                    : "This screen is in flipped portrait now. Turn it over to portrait (90\u00B0) now?") +
                "\n\nYes: rotate now. You can still keep or revert the change.\n" +
                "No: only save the setting. It is used the next time you switch to portrait.";
            IWin32Window owner = Visible ? this : null;
            if (MessageBox.Show(owner, question, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            if (!Apply(PortraitValue(), false))
            {
                syncingFlipped = true;
                flippedBox.Checked = current == 3;   // also syncs the menu item and saves it
                syncingFlipped = false;
            }
        }

        void RefreshDisplays()
        {
            string selected = displayBox.SelectedItem is DisplayInfo ? ((DisplayInfo)displayBox.SelectedItem).DeviceName : null;
            List<DisplayInfo> list = Displays.GetAll();

            displayBox.BeginUpdate();
            displayBox.Items.Clear();
            foreach (DisplayInfo d in list) displayBox.Items.Add(d);
            displayBox.EndUpdate();

            DisplayInfo pick = null;
            foreach (DisplayInfo d in list) if (d.DeviceName == selected) pick = d;
            if (pick == null) pick = Displays.PickDefault(list);
            if (pick != null) displayBox.SelectedItem = pick;

            displayStatus = list.Count == 0 ? "No displays found." : "";
            UpdateStatus();
        }

        // orientation -1 = toggle. fromOutside = hotkey or tray, where the main window may be hidden.
        // Returns false when nothing was kept (reverted, error, busy or no display).
        bool Apply(int orientation, bool fromOutside)
        {
            if (busy) return false;
            DisplayInfo d = displayBox.SelectedItem as DisplayInfo;
            if (d == null)
            {
                if (fromOutside) tray.ShowBalloonTip(5000, AppInfo.Name, "No displays found.", ToolTipIcon.Error);
                return false;
            }
            if (orientation < 0) orientation = d.IsPortrait ? 0 : PortraitValue();

            IWin32Window owner = Visible ? this : null;
            busy = true;
            try
            {
                return Displays.ChangeWithConfirm(owner, d.DeviceName, orientation, timeout);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                busy = false;
                RefreshDisplays();
            }
        }

        public static bool LoadFlipped()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                    return k != null && Convert.ToInt32(k.GetValue("PortraitFlipped", 0)) == 1;
            }
            catch { return false; }
        }

        static void SaveFlipped(bool value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey))
                    k.SetValue("PortraitFlipped", value ? 1 : 0, RegistryValueKind.DWord);
            }
            catch { }
        }

        public static int LoadTimeout()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                {
                    if (k == null) return DefaultTimeout;
                    int t = Convert.ToInt32(k.GetValue("TimeoutSeconds", DefaultTimeout));
                    return Math.Max(3, Math.Min(120, t));
                }
            }
            catch { return DefaultTimeout; }
        }

        static void SaveTimeout(int seconds)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey))
                    k.SetValue("TimeoutSeconds", seconds, RegistryValueKind.DWord);
            }
            catch { }
        }
    }

    // Tasks in the taskbar button's right-click menu (jump list). Each one runs the exe with an argument,
    // which the second instance passes on to the running copy (see Program.RunSingleInstance).
    static class JumpListTasks
    {
        [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IObjectArray
        {
            void GetCount(out uint count);
            void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object obj);
        }

        [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IObjectCollection
        {
            void GetCount(out uint count);
            void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object obj);
            void AddObject([MarshalAs(UnmanagedType.Interface)] object obj);
            void AddFromArray(IObjectArray source);
            void RemoveObjectAt(uint index);
            void Clear();
        }

        [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICustomDestinationList
        {
            void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
            void BeginList(out uint minSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
            void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string category, IObjectArray items);
            void AppendKnownCategory(int category);
            void AddUserTasks(IObjectArray tasks);
            void CommitList();
            void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
            void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string appId);
            void AbortList();
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int max, IntPtr findData, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        // Only the VT_LPWSTR case is used. Two pointer-sized fields give the right size on x86 (16) and x64 (24).
        [StructLayout(LayoutKind.Sequential)]
        struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out PROPERTYKEY key);
            void GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            void SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            void Commit();
        }

        static object Create(string clsid)
        {
            return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid)));
        }

        static object MakeTask(string title, string args)
        {
            IShellLinkW link = (IShellLinkW)Create("00021401-0000-0000-C000-000000000046");
            link.SetPath(Application.ExecutablePath);
            link.SetArguments(args);
            link.SetIconLocation(Application.ExecutablePath, 0);
            link.SetDescription(title);

            PROPERTYKEY titleKey = new PROPERTYKEY();
            titleKey.fmtid = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
            titleKey.pid = 2;
            PROPVARIANT value = new PROPVARIANT();
            value.vt = 31; // VT_LPWSTR
            value.p = Marshal.StringToCoTaskMemUni(title);
            try
            {
                IPropertyStore store = (IPropertyStore)link;
                store.SetValue(ref titleKey, ref value);
                store.Commit();
            }
            finally { Marshal.FreeCoTaskMem(value.p); }
            return link;
        }

        public static void Update()
        {
            try
            {
                ICustomDestinationList list = (ICustomDestinationList)Create("77F10CF0-3DB5-4966-B520-B7C54FD35ED6");
                Guid arrayId = typeof(IObjectArray).GUID;
                uint slots;
                object removed;
                list.BeginList(out slots, ref arrayId, out removed);

                IObjectCollection tasks = (IObjectCollection)Create("2D3468C1-36A7-43B6-AC24-D3F02FD9607A");
                tasks.AddObject(MakeTask("Minimize to tray", "--hide"));
                tasks.AddObject(MakeTask("Exit " + AppInfo.Name, "--exit"));
                list.AddUserTasks((IObjectArray)tasks);
                list.CommitList();
            }
            catch { } // The jump list is a convenience; never fail startup over it.
        }
    }

    static class Program
    {
        const string MutexName = @"Local\PivotKey.SingleInstance";
        const string ShowEventName = @"Local\PivotKey.Show";
        const string HideEventName = @"Local\PivotKey.Hide";
        const string ExitEventName = @"Local\PivotKey.Exit";

        public enum Command { Show, Hide, Exit }

        static System.Threading.RegisteredWaitHandle OnSignal(System.Threading.WaitHandle ev, Control form, MethodInvoker action)
        {
            return System.Threading.ThreadPool.RegisterWaitForSingleObject(ev, delegate
            {
                try { form.BeginInvoke(action); } catch { }
            }, null, -1, false);
        }

        // Only one window/tray instance (it owns the hotkeys). A second launch passes its command to the first one:
        // a plain launch shows it, --hide sends it to the tray, --exit closes it.
        static void RunSingleInstance(int timeout, bool startInTray, Command command)
        {
            bool created;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    string name = command == Command.Exit ? ExitEventName
                        : command == Command.Hide ? HideEventName : ShowEventName;
                    try
                    {
                        using (System.Threading.EventWaitHandle ev = System.Threading.EventWaitHandle.OpenExisting(name))
                            ev.Set();
                    }
                    catch { }
                    return;
                }
                if (command == Command.Exit) return;   // Nothing is running, so there is nothing to exit.

                using (System.Threading.EventWaitHandle showEv = new System.Threading.EventWaitHandle(
                    false, System.Threading.EventResetMode.AutoReset, ShowEventName))
                using (System.Threading.EventWaitHandle hideEv = new System.Threading.EventWaitHandle(
                    false, System.Threading.EventResetMode.AutoReset, HideEventName))
                using (System.Threading.EventWaitHandle exitEv = new System.Threading.EventWaitHandle(
                    false, System.Threading.EventResetMode.AutoReset, ExitEventName))
                {
                    MainForm form = new MainForm(timeout, startInTray || command == Command.Hide);
                    JumpListTasks.Update();
                    System.Threading.RegisteredWaitHandle w1 = OnSignal(showEv, form, form.ShowFromLaunch);
                    System.Threading.RegisteredWaitHandle w2 = OnSignal(hideEv, form, form.HideToTray);
                    System.Threading.RegisteredWaitHandle w3 = OnSignal(exitEv, form, form.ExitApp);
                    Application.Run(form);
                    w1.Unregister(null); w2.Unregister(null); w3.Unregister(null);
                }
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Prefs.MigrateFromDisplayRotator();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool toggle = false;
            bool tray = false;
            Program.Command command = Program.Command.Show;
            bool flipped = MainForm.LoadFlipped();
            string device = null;
            int timeout = MainForm.LoadTimeout();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--toggle") toggle = true;
                else if (a == "--flipped") flipped = true;
                else if (a == "--tray") tray = true;
                else if (a == "--hide") command = Program.Command.Hide;
                else if (a == "--exit") command = Program.Command.Exit;
                else if (a == "--display" && i + 1 < args.Length) device = args[++i];
                else if (a == "--timeout" && i + 1 < args.Length)
                {
                    int t;
                    if (int.TryParse(args[++i], out t)) timeout = Math.Max(3, Math.Min(120, t));
                }
            }

            // The packaged startup task can't pass --tray, so detect a start at sign-in from the activation kind.
            if (!toggle && !tray && Package.IsPackaged)
            {
                try { tray = StartupTaskHelper.LaunchedAtStartup(); } catch { }
            }

            if (!toggle)
            {
                RunSingleInstance(timeout, tray, command);
                return 0;
            }

            // Quick toggle mode for shortcuts/hotkeys: no main window, just the confirm dialog.
            try
            {
                List<DisplayInfo> list = Displays.GetAll();
                DisplayInfo target = null;
                if (device != null)
                {
                    foreach (DisplayInfo d in list)
                        if (string.Equals(d.DeviceName, device, StringComparison.OrdinalIgnoreCase)) target = d;
                    if (target == null) throw new InvalidOperationException("Display " + device + " was not found.");
                }
                else
                {
                    target = Displays.PickDefault(list);
                    if (target == null) throw new InvalidOperationException("No displays found.");
                }

                int orientation = target.IsPortrait ? 0 : (flipped ? 3 : 1);
                Displays.ChangeWithConfirm(null, target.DeviceName, orientation, timeout);
                WindowLayout.WaitForPending();
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "PivotKey", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
