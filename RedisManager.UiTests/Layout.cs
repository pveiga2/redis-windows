using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RedisManager.UiTests;

/// <summary>Does everything in a window fit: on the screen, inside the window, and side by side.</summary>
internal static class Layout
{
    public static List<string> Problems(Dialog window)
    {
        var problems = new List<string>();
        var area = Screen.FromHandle(window.Handle).WorkingArea;
        var outer = Win32.WindowRect(window.Handle);
        // Windows 10 windows have an invisible border of about 8 pixels.
        var border = SystemInformation.FrameBorderSize.Width + 8;
        if (outer.Left < area.Left - border || outer.Top < area.Top - 1 || outer.Right > area.Right + border || outer.Bottom > area.Bottom + border)
            problems.Add($"the window ({outer.Width} x {outer.Height} pixels) doesn't fit on the screen ({area.Width} x {area.Height} without the taskbar)");

        var controls = Win32.Children(window.Handle);
        foreach (var control in controls)
        {
            var kind = Win32.ClassOf(control).ToUpperInvariant();
            var isButton = kind.Contains(".BUTTON.") || kind == "BUTTON";
            var isInput = kind.Contains(".EDIT.") || kind.Contains(".COMBOBOX.");
            var isText = kind.Contains(".STATIC.");
            if (!isButton && !isInput && !isText)
                continue;
            var rect = Win32.WindowRect(control);
            if (rect.Width == 0 || rect.Height == 0 || isText && Win32.ControlText(control).Length == 0)
                continue;

            // What of it can be seen, and whether scrolling shows the rest.
            var seen = Rectangle.Intersect(rect, area);
            var scrolls = false;
            for (var parent = Win32.ParentOf(control); ; parent = Win32.ParentOf(parent))
            {
                seen = Rectangle.Intersect(seen, Win32.ClientRect(parent));
                scrolls |= Win32.HasStyle(parent, Win32.WS_VSCROLL);
                if (parent == window.Handle || parent == IntPtr.Zero)
                    break;
            }
            var hidden = rect.Width - seen.Width > 2 || rect.Height - seen.Height > 2;
            if (hidden && !(scrolls && rect.Width - seen.Width <= 2))
                problems.Add($"{Describe(control)} is cut off");
        }

        // Side by side: controls with the same parent must not cover each other.
        foreach (var group in controls.GroupBy(Win32.ParentOf))
        {
            var list = group.Where(c => Win32.ClassOf(c).StartsWith("WindowsForms", StringComparison.Ordinal)).ToList();
            for (var i = 0; i < list.Count; i++)
            {
                for (var j = i + 1; j < list.Count; j++)
                {
                    var overlap = Rectangle.Intersect(Win32.WindowRect(list[i]), Win32.WindowRect(list[j]));
                    if (overlap.Width > 2 && overlap.Height > 2)
                        problems.Add($"{Describe(list[i])} and {Describe(list[j])} cover each other");
                }
            }
        }
        return problems;
    }

    private static string Describe(IntPtr control)
    {
        var text = Win32.ControlText(control).Replace("\r\n", " ");
        var parts = Win32.ClassOf(control).Split('.');
        return $"\"{(text.Length > 60 ? text.Substring(0, 60) + "..." : text)}\" ({(parts.Length > 1 ? parts[1].ToLowerInvariant() : parts[0])})";
    }

    public static void Check(Dialog window)
    {
        var problems = Problems(window);
        Expect.That(problems.Count == 0, $"In \"{window.Title}\" not everything fits: {string.Join("; ", problems)}.");
    }
}
