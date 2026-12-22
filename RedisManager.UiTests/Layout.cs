using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace RedisManager.UiTests;

/// <summary>Does everything in a window fit: on the screen, inside the window, and side by side.</summary>
internal static class Layout
{
    /// <param name="alwaysInView">Buttons that must show without scrolling.</param>
    public static List<string> Problems(Dialog window, params string[] alwaysInView)
    {
        WaitForRest(window);
        var problems = new List<string>();
        var area = Screen.FromHandle(window.Handle).WorkingArea;
        var outer = Win32.WindowRect(window.Handle);
        // Windows 10 windows have an invisible border of about 8 pixels.
        var border = SystemInformation.FrameBorderSize.Width + 8;
        if (outer.Left < area.Left - border || outer.Top < area.Top - 1 || outer.Right > area.Right + border || outer.Bottom > area.Bottom + border)
            problems.Add($"the window ({outer.Width} x {outer.Height} pixels) doesn't fit on the screen ({area.Width} x {area.Height} without the taskbar)");

        var controls = Win32.Children(window.Handle);
        foreach (var name in alwaysInView.Where(n => !controls.Any(c => Win32.ControlText(c) == n)))
            problems.Add($"\"{name}\" is missing");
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

            // From the inside out: each parent must show all of it, or be able to scroll to it.
            var mayScroll = !alwaysInView.Contains(Win32.ControlText(control));
            var place = rect;
            var hidden = false;
            for (var parent = Win32.ParentOf(control); parent != IntPtr.Zero && !hidden; parent = Win32.ParentOf(parent))
            {
                var view = Win32.ClientRect(parent);
                if (mayScroll && Win32.HasStyle(parent, Win32.WS_VSCROLL) && Win32.ScrollRange(parent, out var above, out var below))
                {
                    hidden = !Inside(place, new Rectangle(view.Left, view.Top - above, view.Width, above + view.Height + below));
                    // Scrolled to, it is somewhere in this view; that is what the next parent has to show.
                    place = new Rectangle(place.Left, view.Top, place.Width, view.Height);
                }
                else
                {
                    hidden = !Inside(place, view);
                }
                if (parent == window.Handle)
                    break;
            }
            if (hidden || !Inside(place, area))
                problems.Add($"{Describe(control)} is cut off");
        }

        // A page that scrolls must end where its controls end, not go on into empty space.
        foreach (var group in controls.Where(c => Win32.ClassOf(c).StartsWith("WindowsForms", StringComparison.Ordinal))
            .GroupBy(Win32.ParentOf).Where(g => Win32.HasStyle(g.Key, Win32.WS_VSCROLL)))
        {
            if (!Win32.ScrollRange(group.Key, out _, out var below))
                continue;
            var view = Win32.ClientRect(group.Key);
            var empty = below - Math.Max(0, group.Max(c => Win32.WindowRect(c).Bottom) - view.Bottom);
            if (empty > view.Height / 4)
                problems.Add($"the page with {Describe(group.First())} scrolls {empty} pixels past its end, into empty space");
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

    /// <summary>A page that was just opened still moves its controls and may get its scroll bar a moment later.</summary>
    private static void WaitForRest(Dialog window)
    {
        string Look() => string.Join(" ", Win32.Children(window.Handle).Select(c => $"{c}{Win32.WindowRect(c)}{Win32.HasStyle(c, Win32.WS_VSCROLL)}"));
        var before = Look();
        for (var i = 0; i < 10; i++)
        {
            Thread.Sleep(300);
            var now = Look();
            if (now == before)
                return;
            before = now;
        }
    }

    /// <summary>Two pixels of the frame may be missing; nobody sees that.</summary>
    private static bool Inside(Rectangle part, Rectangle whole)
    {
        var seen = Rectangle.Intersect(part, whole);
        return part.Width - seen.Width <= 2 && part.Height - seen.Height <= 2;
    }

    private static string Describe(IntPtr control)
    {
        var text = Win32.ControlText(control).Replace("\r\n", " ");
        var parts = Win32.ClassOf(control).Split('.');
        return $"\"{(text.Length > 60 ? text.Substring(0, 60) + "..." : text)}\" ({(parts.Length > 1 ? parts[1].ToLowerInvariant() : parts[0])})";
    }

    public static void Check(Dialog window, params string[] alwaysInView)
    {
        var problems = Problems(window, alwaysInView);
        Expect.That(problems.Count == 0, $"In \"{window.Title}\" not everything fits: {string.Join("; ", problems)}.");
    }
}
