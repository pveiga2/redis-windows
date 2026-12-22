using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Interop.UIAutomationClient;

namespace RedisManager.UiTests;

/// <summary>A test found something wrong; the message says what, in plain words.</summary>
internal sealed class CheckFailedException(string message) : Exception(message);

internal static class Expect
{
    public static void That(bool ok, string otherwise)
    {
        if (!ok)
            throw new CheckFailedException(otherwise);
    }

    public static void Same<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailedException($"{what}: expected \"{expected}\", but it is \"{actual}\".");
    }

    public static void Contains(string part, string text, string what)
    {
        if (text.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0)
            throw new CheckFailedException($"{what} should mention \"{part}\", but says: \"{text}\"");
    }

    /// <summary>Waits until something is true; Windows and Redis need their time.</summary>
    public static void Soon(Func<bool> condition, string what, double seconds = 10) => Soon(condition, () => what, seconds);

    /// <summary>The same, with a text that tells how things are at the end of the wait.</summary>
    public static void Soon(Func<bool> condition, Func<string> what, double seconds = 10)
    {
        var watch = Stopwatch.StartNew();
        Exception? last = null;
        while (true)
        {
            try
            {
                last = null;
                if (condition())
                    return;
            }
            catch (Exception ex) when (ex is COMException or CheckFailedException or InvalidOperationException or System.IO.IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException)
            {
                last = ex;
            }
            if (watch.Elapsed.TotalSeconds > seconds)
                throw new CheckFailedException($"Waited {seconds:0} s for this, in vain: {Describe(what)}." + (last != null ? " " + last.Message : ""));
            Thread.Sleep(100);
        }
    }

    private static string Describe(Func<string> what)
    {
        try { return what(); }
        catch (Exception ex) { return $"(can't be told: {ex.Message})"; }
    }
}

/// <summary>What a control is, in UI Automation's numbers.</summary>
internal enum Kind
{
    Button = 50000, CheckBox = 50002, ComboBox = 50003, Edit = 50004, Link = 50005, ListItem = 50007, List = 50008,
    MenuItem = 50011, Radio = 50013, Spinner = 50016, TabItem = 50019, Text = 50020, DataItem = 50029, Document = 50030,
    SplitButton = 50031, HeaderItem = 50035
}

/// <summary>One thing on the screen: a button, a field, a line in a list.</summary>
internal sealed class Element
{
    private static readonly IUIAutomation Automation = new CUIAutomation();

    private readonly IUIAutomationElement _element;
    /// <summary>The window it is in.</summary>
    public IntPtr Window { get; }

    private Element(IUIAutomationElement element, IntPtr window)
    {
        _element = element;
        Window = window;
    }

    /// <summary>The same element, in the window that shows it: a menu's lines are listed with their button, but clicked in the menu.</summary>
    public Element ShownIn(IntPtr window) => new(_element, window);

    /// <summary>Everything in a window that can be seen, in the order Windows lists it.</summary>
    public static List<Element> AllIn(IntPtr window)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return List(Automation.ElementFromHandle(window).FindAll(TreeScope.TreeScope_Descendants, Automation.CreateTrueCondition()), window)
                    .Where(e => e.IsShown).ToList();
            }
            catch (COMException) when (attempt < 5)
            {
                Thread.Sleep(100); // the window changed while it was read
            }
        }
    }

    private static List<Element> List(IUIAutomationElementArray? found, IntPtr window)
    {
        var list = new List<Element>();
        for (var i = 0; i < (found?.Length ?? 0); i++)
            list.Add(new Element(found!.GetElement(i), window));
        return list;
    }

    public List<Element> Children() => List(_element.FindAll(TreeScope.TreeScope_Children, Automation.CreateTrueCondition()), Window);

    private object? Property(int id)
    {
        try { return _element.GetCurrentPropertyValue(id); }
        catch (COMException) { return null; }
    }

    public string Name => Property(30005) as string ?? "";
    public Kind Kind => (Kind)(Property(30003) as int? ?? 0);
    public bool Enabled => Property(30010) as bool? ?? false;
    public string Id => Property(30011) as string ?? "";
    public IntPtr Handle => new(Property(30020) as int? ?? 0);
    private int State => Property(30096) as int? ?? 0;
    public bool Checked => (State & 0x10) != 0;
    public bool Selected => (State & 0x02) != 0 || Property(30079) as bool? == true;

    /// <summary>The text in a field.</summary>
    public string Value => Handle != IntPtr.Zero ? Win32.ControlText(Handle)
        : Property(30045) as string is { Length: > 0 } value ? value : Property(30093) as string ?? "";

    public Rectangle Bounds
    {
        get
        {
            try
            {
                var r = _element.CurrentBoundingRectangle;
                return Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom);
            }
            catch (COMException) { return Rectangle.Empty; }
        }
    }

    private bool IsShown => Bounds is { Width: > 0, Height: > 0 } && (Handle == IntPtr.Zero || Win32.IsWindowVisible(Handle));

    public Point Centre
    {
        get
        {
            var b = Bounds;
            return new Point(b.Left + b.Width / 2, b.Top + b.Height / 2);
        }
    }

    /// <summary>Puts the mouse on it and clicks. Fails if a person couldn't: greyed out, covered or off the screen.</summary>
    public void Click(int times = 1, bool right = false, Point? at = null)
    {
        Expect.That(Enabled, $"\"{Name}\" is greyed out, so it can't be clicked.");
        PointAt(at);
        Win32.Mouse.Click(times, right);
        Thread.Sleep(80);
    }

    /// <summary>Clicks even if it is greyed out: nothing may happen then.</summary>
    public void ClickAnyway(int times = 1)
    {
        PointAt(null);
        Win32.Mouse.Click(times);
        Thread.Sleep(80);
    }

    private void PointAt(Point? at)
    {
        var point = at ?? Centre;
        var root = Win32.RootAt(point);
        if (root != Window)
        {
            Win32.BringToFront(Window);
            Thread.Sleep(150);
            root = Win32.RootAt(point);
        }
        Expect.That(root == Window, $"\"{Name}\" can't be clicked: at its place on the screen is " +
                                    (root == IntPtr.Zero ? "nothing (it is off the screen)." : $"the window \"{Win32.Title(root)}\"."));
        Win32.Mouse.MoveTo(point);
    }

    /// <summary>Clicks into the field and types over what is there.</summary>
    public void Enter(string text)
    {
        // Near the left edge: number fields have their arrows on the right.
        var b = Bounds;
        Click(at: new Point(b.Left + Math.Min(12, b.Width / 2), b.Top + b.Height / 2));
        Win32.Keyboard.Press(Keys.End);
        Win32.Keyboard.Press(Keys.Home, Keys.ShiftKey);
        Win32.Keyboard.Press(Keys.Delete);
        Win32.Keyboard.Type(text);
        Thread.Sleep(80);
    }

    /// <summary>Opens a drop-down list and goes down to the line with this text.</summary>
    public void Choose(string text)
    {
        Click();
        Thread.Sleep(200);
        Win32.Keyboard.Press(Keys.Home);
        for (var i = 0; i < 25 && Value != text; i++)
            Win32.Keyboard.Press(Keys.Down);
        Win32.Keyboard.Press(Keys.Enter);
        Thread.Sleep(100);
        Expect.Same(text, Value, "The chosen line of the drop-down list");
    }

    public override string ToString() => $"{Kind} \"{Name}\" id={Id} {Bounds}{(Enabled ? "" : " (off)")}{(Checked ? " (checked)" : "")} state=0x{State:x}";
}

/// <summary>A window of RedisManager: the main one or a dialog.</summary>
internal sealed class Dialog(IntPtr handle)
{
    public IntPtr Handle { get; } = handle;
    public string Title => Win32.Title(Handle);
    public bool IsOpen => Win32.IsWindow(Handle) && Win32.IsWindowVisible(Handle);
    public bool IsMessageBox => Win32.ClassOf(Handle) == "#32770";

    public List<Element> All() => Element.AllIn(Handle);

    /// <summary>Every text in the window, for "does it say ...".</summary>
    public string Text() => string.Join("\n", All().Where(e => e.Kind is Kind.Text or Kind.Edit or Kind.Document)
        .Select(e => e.Kind == Kind.Text ? e.Name : e.Value).Where(t => t.Length > 0));

    public Element? Find(string name, params Kind[] kinds) =>
        All().Where(e => e.Name == name && (kinds.Length == 0 || kinds.Contains(e.Kind)))
            // The X in the title bar is a button called Close, too.
            .OrderBy(e => e.Handle == IntPtr.Zero ? 1 : 0).FirstOrDefault();

    public Element Get(string name, params Kind[] kinds)
    {
        Element? found = null;
        try
        {
            Expect.Soon(() => (found = Find(name, kinds)) != null, "", 5);
        }
        catch (CheckFailedException)
        {
            throw new CheckFailedException($"\"{name}\" is not in the window \"{Title}\".");
        }
        return found!;
    }

    private static readonly Kind[] ButtonKinds = [Kind.Button, Kind.MenuItem, Kind.SplitButton];

    public Element Button(string name) => Get(name, ButtonKinds);
    public Element Option(string name) => Get(name, Kind.Radio, Kind.CheckBox);

    /// <summary>The field to the right of a label, as a person finds it.</summary>
    public Element Field(string label)
    {
        Element? found = null;
        Expect.Soon(() =>
        {
            var all = All();
            foreach (var caption in all.Where(e => e.Kind == Kind.Text && e.Name == label))
            {
                var c = caption.Bounds;
                var middle = c.Top + c.Height / 2;
                var inputs = all.Where(e => e.Kind is Kind.Edit or Kind.ComboBox && e.Bounds.Left >= c.Left && e.Bounds.Top <= middle && e.Bounds.Bottom >= middle).ToList();
                // A number field is a frame (called a drop-down list) with the text field inside; only the inner one knows the number.
                found = inputs.Where(e => !inputs.Any(i => i.Kind == Kind.Edit && i.Bounds != e.Bounds && e.Bounds.Contains(i.Bounds)))
                    .OrderBy(e => e.Bounds.Left).ThenBy(e => e.Kind == Kind.Edit ? 0 : 1).FirstOrDefault();
                if (found != null)
                    return true;
            }
            return false;
        }, $"a field next to \"{label}\" in the window \"{Title}\"", 5);
        return found!;
    }

    public void Tab(string name)
    {
        Get(name, Kind.TabItem).Click();
        Thread.Sleep(200);
    }

    /// <summary>Clicks a button of a Windows message box: 1 OK, 2 Cancel, 6 Yes, 7 No (any language).</summary>
    public void Answer(int button)
    {
        Expect.That(IsMessageBox, $"\"{Title}\" is not a question with buttons.");
        var id = button.ToString();
        var match = All().FirstOrDefault(e => e.Kind == Kind.Button && e.Handle != IntPtr.Zero && e.Id == id);
        Expect.That(match != null, $"The question \"{Title}\" has no button {button}.");
        match!.Click();
        ExpectClosed();
    }

    public void ExpectClosed(double seconds = 5) => Expect.Soon(() => !IsOpen, $"the window \"{Title}\" closes", seconds);
}
