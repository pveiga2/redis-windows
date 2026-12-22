using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RedisManager.UiTests;

/// <summary>The Windows calls the tests need: windows, mouse, keyboard, screen size.</summary>
internal static class Win32
{
    #region Windows

    private delegate bool EnumProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref POINT point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, StringBuilder lParam, int flags, int timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, int flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] public static extern int GetGuiResources(IntPtr process, int flags);

    [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr window, int bar, ref SCROLLINFO info);

    [StructLayout(LayoutKind.Sequential)]
    private struct SCROLLINFO { public int Size, Mask, Min, Max, Page, Position, TrackPosition; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    public static List<IntPtr> TopWindows(int processId)
    {
        var list = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == processId && IsWindowVisible(window))
                list.Add(window);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>All visible controls in a window, at any depth.</summary>
    public static List<IntPtr> Children(IntPtr window)
    {
        var list = new List<IntPtr>();
        EnumChildWindows(window, (child, _) =>
        {
            if (IsWindowVisible(child))
                list.Add(child);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static IntPtr ParentOf(IntPtr window) => GetAncestor(window, 1); // GA_PARENT

    public static Rectangle WindowRect(IntPtr window) =>
        GetWindowRect(window, out var r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;

    public static Rectangle ClientRect(IntPtr window)
    {
        if (!GetClientRect(window, out var r))
            return Rectangle.Empty;
        var origin = new POINT();
        ClientToScreen(window, ref origin);
        return new Rectangle(origin.X, origin.Y, r.Right, r.Bottom);
    }

    /// <summary>The window's title.</summary>
    public static string Title(IntPtr window)
    {
        var text = new StringBuilder(1024);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    /// <summary>The text in a control of another program.</summary>
    public static string ControlText(IntPtr window)
    {
        const int WM_GETTEXT = 0x000D, SMTO_ABORTIFHUNG = 2;
        var text = new StringBuilder(64 * 1024);
        SendMessageTimeout(window, WM_GETTEXT, new IntPtr(text.Capacity), text, SMTO_ABORTIFHUNG, 3000, out _);
        return text.ToString();
    }

    public static string ClassOf(IntPtr window)
    {
        var text = new StringBuilder(256);
        GetClassName(window, text, text.Capacity);
        return text.ToString();
    }

    public static bool HasStyle(IntPtr window, int style) => (GetWindowLong(window, -16) & style) == style;
    public const int WS_VSCROLL = 0x00200000, WS_CAPTION = 0x00C00000;

    /// <summary>How many pixels a window's vertical scroll bar can still scroll up and down.</summary>
    public static bool ScrollRange(IntPtr window, out int above, out int below)
    {
        var info = new SCROLLINFO { Size = Marshal.SizeOf(typeof(SCROLLINFO)), Mask = 1 | 2 | 4 }; // range, page, position
        var known = GetScrollInfo(window, 1, ref info);
        above = info.Position - info.Min;
        below = Math.Max(0, info.Max - info.Page + 1 - info.Position);
        return known;
    }

    /// <summary>Scrolls a window down, like clicks on the lower arrow of its scroll bar.</summary>
    public static void ScrollDown(IntPtr window, int clicks)
    {
        for (var i = 0; i < clicks; i++)
            PostMessage(window, 0x0115, new IntPtr(1), IntPtr.Zero); // WM_VSCROLL, SB_LINEDOWN
    }

    /// <summary>Asks a window to close, like its X button.</summary>
    // WM_SYSCOMMAND with SC_CLOSE, as the X sends it; a bare WM_CLOSE counts as "closed by Task Manager", which asks nothing.
    public static void PostClose(IntPtr window) => PostMessage(window, 0x0112, new IntPtr(0xF060), IntPtr.Zero);

    /// <summary>The top-level window a click at this point would go to.</summary>
    public static IntPtr RootAt(Point point) => GetAncestor(WindowFromPoint(new POINT { X = point.X, Y = point.Y }), 2); // GA_ROOT

    public static void Resize(IntPtr window, int width, int height) => SetWindowPos(window, IntPtr.Zero, 0, 0, width, height, 0x0002 | 0x0004 | 0x0010);

    public static void BringToFront(IntPtr window)
    {
        for (var i = 0; i < 10 && GetForegroundWindow() != window; i++)
        {
            // Windows only lets the program the user last typed in change the
            // front window; a key press without effect makes that this one.
            Keyboard.Press(Keys.F24);
            ShowWindow(window, 5);
            SetForegroundWindow(window);
            Thread.Sleep(100);
        }
    }

    #endregion

    #region Mouse and keyboard

    [DllImport("user32.dll", SetLastError = true)] private static extern int SendInput(int count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public int Type; public UNION Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct UNION
    {
        [FieldOffset(0)] public MOUSEINPUT Mouse;
        [FieldOffset(0)] public KEYBDINPUT Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int X, Y, Data, Flags, Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public short Vk, Scan; public int Flags, Time; public IntPtr Extra; }

    private static void Send(params INPUT[] inputs)
    {
        if (SendInput(inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) != inputs.Length)
            throw new InvalidOperationException($"Windows did not accept the mouse or keyboard input (error {Marshal.GetLastWin32Error()}). Is the desktop locked?");
    }

    internal static class Mouse
    {
        private static INPUT Button(int flags) => new() { Type = 0, Data = new UNION { Mouse = new MOUSEINPUT { Flags = flags } } };

        public static void MoveTo(Point point)
        {
            SetCursorPos(point.X, point.Y);
            Thread.Sleep(30);
        }

        /// <summary>Clicks where the mouse is, several times as fast as a very impatient person.</summary>
        public static void Click(int times = 1, bool right = false)
        {
            for (var i = 0; i < times; i++)
            {
                if (i > 0)
                    Thread.Sleep(40);
                Send(Button(right ? 0x0008 : 0x0002));
                Send(Button(right ? 0x0010 : 0x0004));
            }
        }
    }

    internal static class Keyboard
    {
        private static INPUT Key(Keys key, bool up)
        {
            var extended = key is Keys.Delete or Keys.Home or Keys.End or Keys.Up or Keys.Down or Keys.Left or Keys.Right;
            return new INPUT { Type = 1, Data = new UNION { Key = new KEYBDINPUT { Vk = (short)key, Flags = (up ? 2 : 0) | (extended ? 1 : 0) } } };
        }

        /// <summary>Presses a key, with others held down: Press(Keys.E, Keys.ControlKey).</summary>
        public static void Press(Keys key, params Keys[] held)
        {
            foreach (var h in held)
                Send(Key(h, false));
            Send(Key(key, false));
            Send(Key(key, true));
            for (var i = held.Length - 1; i >= 0; i--)
                Send(Key(held[i], true));
            Thread.Sleep(30);
        }

        public static void Type(string text)
        {
            foreach (var c in text)
            {
                Send(new INPUT { Type = 1, Data = new UNION { Key = new KEYBDINPUT { Scan = (short)c, Flags = 4 } } });
                Send(new INPUT { Type = 1, Data = new UNION { Key = new KEYBDINPUT { Scan = (short)c, Flags = 4 | 2 } } });
                Thread.Sleep(5);
            }
        }
    }

    #endregion

    #region Screen

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE settings);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettings(ref DEVMODE settings, int flags);

    /// <summary>Changes the screen size until sign-out; false if this screen can't show it.</summary>
    public static bool SetScreenSize(int width, int height)
    {
        var mode = new DEVMODE { Size = (short)Marshal.SizeOf(typeof(DEVMODE)) };
        if (!EnumDisplaySettings(null, -1, ref mode))
            return false;
        if (mode.PelsWidth == width && mode.PelsHeight == height)
            return true;
        mode.PelsWidth = width;
        mode.PelsHeight = height;
        mode.Fields = 0x00080000 | 0x00100000; // width and height
        var ok = ChangeDisplaySettings(ref mode, 0) == 0;
        Thread.Sleep(1500);
        return ok;
    }

    public static Size ScreenSize()
    {
        var mode = new DEVMODE { Size = (short)Marshal.SizeOf(typeof(DEVMODE)) };
        return EnumDisplaySettings(null, -1, ref mode) ? new Size(mode.PelsWidth, mode.PelsHeight) : Size.Empty;
    }

    [DllImport("kernel32.dll")] private static extern int SetThreadExecutionState(int flags);
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32.dll")] private static extern int GetConsoleProcessList(int[] list, int count);

    /// <summary>No screen saver or dark screen while the tests run, and no console window in the way.</summary>
    public static void PrepareDesktop()
    {
        SetThreadExecutionState(unchecked((int)0x80000000) | 1 | 2);
        if (GetConsoleProcessList(new int[4], 4) == 1)
            ShowWindow(GetConsoleWindow(), 6);
    }

    public static int ScalingPercent()
    {
        using var graphics = Graphics.FromHwnd(IntPtr.Zero);
        return (int)Math.Round(graphics.DpiX / 96f * 100);
    }

    public static void Screenshot(string file)
    {
        var size = ScreenSize();
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(0, 0, 0, 0, size);
        bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }

    #endregion
}
