using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace RedisManager.UiTests;

/// <summary>One line of the service list, as shown.</summary>
internal sealed class Row(Element element, List<string> cells)
{
    public Element Element { get; } = element;
    private string Cell(int column) => column < cells.Count ? cells[column] : "";
    public string Name => Cell(0);
    public string Status => Cell(1);
    public string Redis => Cell(2);
    public string Port => Cell(3);
    public string StartType => Cell(4);
    public string Account => Cell(5);
    public override string ToString() => string.Join(" | ", cells);
}

/// <summary>The running RedisManager.exe, used through its windows only.</summary>
internal sealed class App(string exe)
{
    private Process? _process;

    public Dialog Main { get; private set; } = new(IntPtr.Zero);
    public Process Process => _process ?? throw new CheckFailedException("Redis Manager is not running.");
    public bool Running => _process is { HasExited: false };

    public void Start()
    {
        _process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
        Expect.Soon(() =>
        {
            var window = Win32.TopWindows(Process.Id).FirstOrDefault(w => Win32.Title(w) == "Redis Manager");
            if (window == IntPtr.Zero)
                return false;
            Main = new Dialog(window);
            return true;
        }, "the window of Redis Manager opens", 30);
        Win32.BringToFront(Main.Handle);
        // The list is read in the background right after the window opens.
        Expect.Soon(() => Main.All().Any(e => e.Name.StartsWith("Updated ", StringComparison.Ordinal)), "Redis Manager shows its first list of services", 20);
    }

    /// <summary>The windows open besides the main one, the front one first.</summary>
    public List<Dialog> Dialogs() => Win32.TopWindows(Process.Id)
        .Where(w => w != Main.Handle && Win32.HasStyle(w, Win32.WS_CAPTION)).Select(w => new Dialog(w)).ToList();

    public Dialog Dialog(string title, double seconds = 10)
    {
        Dialog? found = null;
        try
        {
            Expect.Soon(() => (found = Dialogs().FirstOrDefault(d => d.Title.StartsWith(title, StringComparison.Ordinal))) != null, "", seconds);
        }
        catch (CheckFailedException)
        {
            var open = Dialogs();
            throw new CheckFailedException($"The window \"{title}\" did not open within {seconds:0} s." +
                                           (open.Count > 0 ? $" Open instead: \"{open[0].Title}\": {open[0].Text()}" : ""));
        }
        Thread.Sleep(200); // let it finish drawing
        return found!;
    }

    public void ExpectNoDialog(double watchSeconds = 1)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            var open = Dialogs();
            Expect.That(open.Count == 0, open.Count == 0 ? "" : $"A window opened that shouldn't: \"{open[0].Title}\": {open[0].Text()}");
            Thread.Sleep(100);
        } while (watch.Elapsed.TotalSeconds < watchSeconds);
    }

    public Row? FindRow(string service)
    {
        var element = Main.All().FirstOrDefault(e => e.Kind is Kind.ListItem or Kind.DataItem && e.Name == service);
        return element == null ? null : new Row(element, element.Children().Where(c => c.Kind != (Kind)50006).Select(c => c.Name).ToList());
    }

    public Row Row(string service) => FindRow(service) ?? throw new CheckFailedException($"{service} is not in the list.");

    /// <summary>Clicks a service in the list; every action after this is about it.</summary>
    public void Select(string service)
    {
        Expect.Soon(() => FindRow(service) != null, $"{service} appears in the list", 15);
        var bounds = Row(service).Element.Bounds;
        Row(service).Element.Click(at: new System.Drawing.Point(bounds.Left + Math.Min(60, bounds.Width / 2), bounds.Top + bounds.Height / 2));
        Expect.Soon(() => Row(service).Element.Selected, $"{service} is selected after a click on it", 3);
    }

    /// <summary>Clicks a toolbar button for a test service; never for a service of this PC that isn't ours.</summary>
    public void Use(string service, string button)
    {
        Expect.That(service.StartsWith(Machine.Prefix, StringComparison.Ordinal), $"{service} is not a test service.");
        if (!Row(service).Element.Selected)
            Select(service);
        Expect.Soon(() => Main.Button(button).Enabled, $"\"{button}\" can be clicked for {service}", 15);
        Main.Button(button).Click();
    }

    public void WaitFor(string service, string status, string redis = "", double seconds = 60) =>
        Expect.Soon(() => FindRow(service) is { } row && row.Status == status && row.Redis == redis,
            () => $"the list shows {service} as \"{status}{(redis.Length > 0 ? ", " + redis : "")}\" (it shows: {FindRow(service)})", seconds);

    public void ExpectButtons(string service, string on, string off)
    {
        Select(service);
        void Check(string names, bool enabled)
        {
            foreach (var name in names.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()))
                Expect.Soon(() => Main.Button(name).Enabled == enabled, () => $"the button \"{name}\" is {(enabled ? "active" : "greyed out")} for {service} ({FindRow(service)})", 5);
        }
        Check(on, true);
        Check(off, false);
    }

    /// <summary>Opens a drop-down button of the toolbar and clicks a line of its menu.</summary>
    public void Menu(string service, string button, string line)
    {
        Use(service, button);
        MenuLine(line).Click();
    }

    public Element MenuLine(string line)
    {
        Element? found = null;
        Expect.Soon(() =>
        {
            foreach (var window in Win32.TopWindows(Process.Id).Where(w => w != Main.Handle && !Win32.HasStyle(w, Win32.WS_CAPTION)))
            {
                // Windows lists the lines of a toolbar button's menu with the button, those of a right-click menu with the menu.
                var area = Win32.WindowRect(window);
                found = Element.AllIn(window).Concat(Main.All().Where(e => e.Kind == Kind.MenuItem && area.Contains(e.Bounds)))
                    .FirstOrDefault(e => e.Name == line)?.ShownIn(window);
                if (found != null)
                    return true;
            }
            return false;
        }, $"the menu shows \"{line}\"", 5);
        return found!;
    }

    /// <summary>Back to the main window with nothing open, whatever the previous test left; restarts the program if it is gone.</summary>
    public void Reset()
    {
        if (!Running || Win32.IsHungAppWindow(Main.Handle))
        {
            Stop();
            Start();
            return;
        }
        for (var i = 0; i < 30; i++)
        {
            var open = Win32.TopWindows(Process.Id).Where(w => w != Main.Handle && Win32.IsWindowEnabled(w) &&
                (Win32.HasStyle(w, Win32.WS_CAPTION) || Win32.ClassOf(w).Contains("Window"))).ToList();
            if (open.Count == 0 && Win32.IsWindowEnabled(Main.Handle))
                break;
            foreach (var window in open)
            {
                Win32.BringToFront(window);
                Win32.Keyboard.Press(Keys.Escape);
                Thread.Sleep(150);
                // A question with only Yes and No has no Escape: that is No.
                if (Win32.IsWindow(window) && Win32.ClassOf(window) == "#32770" &&
                    Element.AllIn(window).FirstOrDefault(e => e.Kind == Kind.Button && e.Handle != IntPtr.Zero && e.Id == "7") is { } no)
                    no.Click();
            }
            Thread.Sleep(200);
        }
        Win32.BringToFront(Main.Handle);
    }

    public void Stop()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill();
            _process.WaitForExit(5000);
        }
        _process?.Dispose();
        _process = null;
    }

    /// <summary>After every test: still there, still answering, and no "unexpected error" window.</summary>
    public void ExpectHealthy()
    {
        Expect.That(Running, "Redis Manager is gone: it crashed or closed itself.");
        Expect.Soon(() => !Win32.IsHungAppWindow(Main.Handle), "Redis Manager answers (its window hangs)", 10);
        var error = Dialogs().FirstOrDefault(d => d.Title.Contains("unexpected error"));
        Expect.That(error == null, error == null ? "" : $"Redis Manager shows an unexpected error: {error.Text()}");
    }
}
