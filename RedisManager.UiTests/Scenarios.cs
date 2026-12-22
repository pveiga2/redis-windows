using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using static RedisManager.UiTests.Win32;

namespace RedisManager.UiTests;

/// <summary>
/// What people do with Redis Manager, in the order they would. Every test
/// starts at the main window and makes sure itself that the services it
/// needs are there, so one failure doesn't cause the next.
/// </summary>
internal sealed class Scenarios(App app, Machine machine, Report report)
{
    public const string A = Machine.Prefix + "A", B = Machine.Prefix + "B";
    public const int PortA = 17001, PortB = 17002, PortNew = 17003, PortTaken = 17004;
    private const int OK = 1, Cancel = 2, Yes = 6, No = 7;

    private Dialog Main => app.Main;

    /// <summary>A program that listens on a port, so Redis can't have it.</summary>
    private static TcpListener Occupy(int port)
    {
        var listener = new TcpListener(IPAddress.Any, port) { ExclusiveAddressUse = true };
        listener.Start();
        return listener;
    }

    #region Adding

    [Test("Main window: everything fits and shows, nothing is active that can't work")]
    public void MainWindow()
    {
        report.Picture("window-main");
        foreach (var name in new[] { "Start", "Stop", "Restart", "Add...", "Remove...", "Settings...", "Access...", "Open", "Start type", "Refresh", "About" })
            Main.Button(name);
        Expect.That(Main.Button("Add...").Enabled, "\"Add...\" is greyed out.");
        Layout.Check(Main);
    }

    [Test("About opens and closes")]
    public void About()
    {
        Main.Button("About").Click();
        var about = app.Dialog("About Redis Manager");
        Layout.Check(about);
        Expect.Contains("without warranty", about.Text(), "The About window");
        about.Button("Close").Click();
        about.ExpectClosed();
    }

    [Test("Add: wrong input is refused with a reason, and Cancel adds nothing")]
    public void AddRefusesWrongInput()
    {
        Keyboard.Press(Keys.N, Keys.ControlKey);
        var add = app.Dialog("Add a Redis service");
        Layout.Check(add, "Install", "Cancel");
        report.Picture("window-add");
        var install = add.Button("Install");
        Expect.That(install.Enabled, "With the suggested values, Install should be possible. The window says: " + add.Text());

        void Refused(string field, string value, string reason)
        {
            var before = add.Field(field).Value;
            add.Field(field).Enter(value);
            Expect.Soon(() => !add.Button("Install").Enabled, $"Install is greyed out for the {field.ToLowerInvariant()} \"{value}\"", 5);
            Expect.Contains(reason, add.Text(), $"The message about the {field.ToLowerInvariant()} \"{value}\"");
            add.Field(field).Enter(before);
            Expect.Soon(() => add.Button("Install").Enabled, () => $"Install is possible again with the {field.ToLowerInvariant()} \"{before}\" ({add.Text()})", 5);
        }

        add.Field("Service name").Enter(A);
        Expect.Same(Machine.ConfigFile(A), add.Field("Config file").Value, "The config file that follows the name");
        Expect.Same(Machine.DataFolder(A), add.Field("Data folder").Value, "The data folder that follows the name");
        Refused("Service name", "a/b", "can't contain");
        Refused("Service name", "", "Enter a service name");
        Refused("Service name", "Spooler", "already exists");
        Refused("Display name", "", "Enter a display name");
        Refused("Data folder", "data", "full path");
        Refused("Data folder", machine.Package, "other than the program folder");
        var taken = Occupy(PortTaken);
        try
        {
            // The dialog looks once at which ports are in use, when it opens.
            add.Button("Cancel").Click();
            add.ExpectClosed();
            Main.Button("Add...").Click();
            add = app.Dialog("Add a Redis service");
            Refused("Port", PortTaken.ToString(), "listens on it");
        }
        finally
        {
            taken.Stop();
        }

        // What was typed by hand stays when the name changes.
        add.Field("Service name").Enter(A);
        add.Field("Display name").Enter("My own name");
        add.Field("Service name").Enter(B);
        Expect.Same("My own name", add.Field("Display name").Value, "The display name typed by hand");
        Expect.Same(Machine.DataFolder(B), add.Field("Data folder").Value, "The data folder that follows the name");

        Keyboard.Press(Keys.Escape);
        add.ExpectClosed();
        app.ExpectNoDialog();
        Expect.That(!Machine.Exists(A) && !Machine.Exists(B) && !Directory.Exists(Machine.Folder(B)), "Cancel left a service or a folder behind.");
    }

    [Test("Add: a new service is installed, runs and answers")]
    public void AddService()
    {
        machine.Remove(A);
        // The Add window knows the services from the list, which is read every 3 seconds.
        Expect.Soon(() => app.FindRow(A) == null, $"{A} disappears from the list");
        Main.Button("Add...").Click();
        var add = app.Dialog("Add a Redis service");
        add.Field("Service name").Enter(A);
        add.Field("Port").Enter(PortA.ToString());
        add.Button("Copy").Click();
        var command = add.All().Select(e => e.Value).First(v => v.Contains("install --service-name"));
        Expect.Same(command, Clipboard(), "The command after Copy");
        // As someone in a hurry: a double click must install once.
        add.Button("Install").Click(times: 2);
        var result = app.Dialog("Add: " + A, 90);
        Layout.Check(result);
        Expect.Contains("installed and started", result.Text(), "The result of Add");
        result.Button("Close").Click();
        result.ExpectClosed();
        app.ExpectNoDialog();

        app.WaitFor(A, "Running", "Responding");
        var row = app.Row(A);
        Expect.Same(PortA.ToString(), row.Port, "The port in the list");
        Expect.Same("Automatic", row.StartType, "The start type in the list");
        Expect.Same(ServiceControllerStatus.Running, Machine.Status(A), "The service in Windows");
        Expect.Same(@"NT SERVICE\" + A, Machine.Account(A), "The account in Windows");
        Expect.Same(2, Machine.StartType(A), "The start type in Windows (2 = automatic)");
        Expect.Same("PONG", Redis.Of(A).Send("PING"), "Redis's answer to PING");
        Expect.That(File.Exists(Machine.ConfigFile(A)), "redis.conf was not created.");
    }

    [Test("Add: a second service can't take the first one's port or data, and stays stopped if asked to")]
    public void AddSecondService()
    {
        machine.Ensure(A, PortA);
        machine.Remove(B);
        app.Select(A);
        Main.Button("Add...").Click();
        var add = app.Dialog("Add a Redis service");
        add.Field("Service name").Enter(B);
        add.Field("Port").Enter(PortA.ToString());
        Expect.Soon(() => !add.Button("Install").Enabled, "Install is greyed out for a port another Redis service has", 5);
        Expect.Contains($"already used by the Redis service \"{A}\"", add.Text(), "The message about the port");
        add.Field("Port").Enter(PortB.ToString());
        add.Field("Data folder").Enter(Machine.DataFolder(A));
        Expect.Soon(() => !add.Button("Install").Enabled, "Install is greyed out for the data folder of another service", 5);
        Expect.Contains("must not share a data folder", add.Text(), "The message about the data folder");
        add.Field("Data folder").Enter(Machine.DataFolder(B));
        add.Field("Start type").Choose("Manual");
        if (add.Option("Start the service now").Checked)
            add.Option("Start the service now").Click();
        add.Button("Install").Click();
        var result = app.Dialog("Add: " + B, 90);
        result.Button("Close").Click();
        result.ExpectClosed();
        app.WaitFor(B, "Stopped");
        Expect.Same(3, Machine.StartType(B), "The start type in Windows (3 = manual)");
        Expect.Same("Manual", app.Row(B).StartType, "The start type in the list");
        app.WaitFor(A, "Running", "Responding");
    }

    #endregion

    #region Start, stop, restart

    [Test("Buttons follow the state of the selected service")]
    public void ButtonsFollowState()
    {
        machine.Ensure(A, PortA);
        machine.Ensure(B, PortB, running: false);
        app.WaitFor(A, "Running", "Responding");
        app.WaitFor(B, "Stopped");
        app.ExpectButtons(A, on: "Stop, Restart, Remove..., Settings..., Access..., Open, Start type", off: "Start");
        app.ExpectButtons(B, on: "Start, Remove..., Settings..., Access..., Open, Start type", off: "Stop, Restart");
        // Clicking a greyed-out button does nothing.
        Main.Button("Stop").ClickAnyway(3);
        app.ExpectNoDialog();
        Expect.Same(ServiceControllerStatus.Stopped, Machine.Status(B), "The service after clicks on a greyed-out button");
    }

    [Test("Stop: Cancel leaves Redis running, OK stops it, Start brings it back with its data")]
    public void StopAndStart()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var redis = Redis.Of(A);
        var run = redis.RunId;
        redis.Send("SET", "uitest:stop", "still here");

        app.Use(A, "Stop");
        var question = app.Dialog("Stop Redis service");
        Expect.Contains(A, question.Text(), "The question");
        question.Answer(Cancel);
        app.ExpectNoDialog();
        Expect.Same(run, redis.RunId, "Redis's run after Cancel");

        app.Use(A, "Stop");
        app.Dialog("Stop Redis service").Answer(OK);
        app.WaitFor(A, "Stopped");
        Expect.Same(ServiceControllerStatus.Stopped, Machine.Status(A), "The service in Windows");

        app.Use(A, "Start");
        app.WaitFor(A, "Running", "Responding");
        Expect.Same("still here", redis.Send("GET", "uitest:stop"), "The key after a stop and a start");
        app.ExpectNoDialog();
    }

    [Test("Restart: once, with the data, however fast it is clicked")]
    public void Restart()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var redis = Redis.Of(A);
        redis.Send("SET", "uitest:restart", "still here");
        var run = redis.RunId;
        app.Select(A);
        Main.Button("Restart").Click(times: 4);
        var question = app.Dialog("Restart Redis service");
        Expect.Same(1, app.Dialogs().Count, "The number of questions after four fast clicks");
        question.Answer(OK);
        // While it works: no second operation on the same service, and F5 does no harm.
        Expect.Soon(() => !Main.Button("Restart").Enabled && !Main.Button("Remove...").Enabled, "the buttons are greyed out while the service restarts", 3);
        for (var i = 0; i < 20; i++)
            Keyboard.Press(Keys.F5);
        app.WaitFor(A, "Running", "Responding");
        app.ExpectNoDialog();
        Expect.That(redis.RunId != run, "Redis was not restarted.");
        Expect.Same("still here", redis.Send("GET", "uitest:restart"), "The key after the restart");
    }

    [Test("Start: five fast clicks start the service once, without an error")]
    public void StartFast()
    {
        machine.Ensure(A, PortA, running: false);
        app.WaitFor(A, "Stopped");
        app.Select(A);
        Main.Button("Start").Click(times: 5);
        app.WaitFor(A, "Running", "Responding");
        app.ExpectNoDialog();
    }

    [Test("Start fails when the port is taken: the reason shows, and it works once the port is free")]
    public void StartWithPortTaken()
    {
        machine.Ensure(A, PortA, running: false);
        app.WaitFor(A, "Stopped");
        var taken = Occupy(PortA);
        try
        {
            app.Use(A, "Start");
            var result = app.Dialog("Start: " + A, 120);
            Layout.Check(result);
            report.Picture("window-start-failed");
            result.Button("Close").Click();
            result.ExpectClosed();
        }
        finally
        {
            taken.Stop();
        }
        // Windows may be restarting the service by itself by now: both ways are fine.
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
    }

    [Test("Stopped by someone else while the question is open: no error")]
    public void StoppedMeanwhile()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        app.Use(A, "Stop");
        var question = app.Dialog("Stop Redis service");
        Machine.StopService(A);
        question.Answer(OK);
        app.WaitFor(A, "Stopped");
        app.ExpectNoDialog();
        Machine.StartService(A);
        app.WaitFor(A, "Running", "Responding");
    }

    [Test("Redis is killed: the list notices, and Windows brings it back")]
    public void RedisKilled()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var redis = Redis.Of(A);
        var run = redis.RunId;
        // Not INFO's process_id: that is MSYS2's own number, not Windows'.
        Machine.KillRedisOn(int.Parse(app.Row(A).Port));
        Expect.Soon(() => app.Row(A).Status != "Running" || app.Row(A).Redis != "Responding", "the list shows that Redis is gone", 20);
        app.WaitFor(A, "Running", "Responding", 120);
        Expect.That(redis.RunId != run, "Redis was not started again.");
        app.ExpectNoDialog();
    }

    [Test("Start type: Disabled switches Start off, Automatic (delayed) and Manual arrive in Windows")]
    public void StartType()
    {
        machine.Ensure(B, PortB, running: false);
        app.WaitFor(B, "Stopped");
        app.Menu(B, "Start type", "Disabled");
        Expect.Soon(() => app.Row(B).StartType == "Disabled", "the list shows Disabled");
        Expect.Same(4, Machine.StartType(B), "The start type in Windows (4 = disabled)");
        app.ExpectButtons(B, on: "Remove..., Settings...", off: "Start, Stop, Restart");
        app.Menu(B, "Start type", "Automatic (delayed)");
        Expect.Soon(() => app.Row(B).StartType == "Automatic (delayed)", "the list shows Automatic (delayed)");
        Expect.That(Machine.StartType(B) == 2 && Machine.Delayed(B), "Windows doesn't have it as automatic (delayed).");
        app.Menu(B, "Start type", "Manual");
        Expect.Soon(() => app.Row(B).StartType == "Manual", "the list shows Manual");
        Expect.Same(3, Machine.StartType(B), "The start type in Windows (3 = manual)");
        app.ExpectButtons(B, on: "Start", off: "Stop");
    }

    #endregion

    #region Settings

    private Dialog OpenSettings(string service)
    {
        app.Use(service, "Settings...");
        return app.Dialog("Redis settings: " + service);
    }

    /// <summary>Save..., the review, and the result.</summary>
    private void Save(Dialog settings, string service, Action<Dialog>? look = null, string expected = "Settings saved")
    {
        Expect.Soon(() => settings.Button("Save...").Enabled, () => $"Save... can be clicked ({settings.Text()})", 5);
        settings.Button("Save...").Click();
        var review = app.Dialog("Review the changes");
        Layout.Check(review);
        look?.Invoke(review);
        review.Button("Save").Click(times: 2);
        CloseResult(service, expected);
    }

    private void CloseResult(string service, string expected)
    {
        var result = app.Dialog("Settings: " + service, 150);
        Layout.Check(result);
        Expect.Contains(expected, result.Text(), "The result of saving");
        result.Button("Close").Click();
        result.ExpectClosed();
        app.ExpectNoDialog();
    }

    private static readonly string[] SettingsPages = { "Connections", "Password", "Memory", "Saving data", "General" };

    [Test("Settings: every tab opens and fits, and without a change there is nothing to save")]
    public void SettingsTabs()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        app.Select(A);
        Keyboard.Press(Keys.E, Keys.ControlKey);
        var settings = app.Dialog("Redis settings: " + A);
        var before = File.ReadAllBytes(Machine.ConfigFile(A));
        foreach (var tab in SettingsPages)
        {
            settings.Tab(tab);
            Layout.Check(settings);
            report.Picture("window-settings-" + tab.Replace(" ", "-").ToLowerInvariant());
            Expect.That(!settings.Button("Save...").Enabled, $"Save... is active on the tab {tab}, although nothing was changed.");
        }
        settings.Button("Cancel").Click();
        settings.ExpectClosed();
        Expect.That(before.SequenceEqual(File.ReadAllBytes(Machine.ConfigFile(A))), "redis.conf changed although nothing was saved.");
    }

    [Test("Settings: port, memory and databases are changed together, and Redis uses them with its data")]
    public void SettingsSave()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        Redis.Of(A).Send("SET", "uitest:settings", "still here");
        var comments = File.ReadAllLines(Machine.ConfigFile(A)).Count(l => l.StartsWith("#", StringComparison.Ordinal));

        var settings = OpenSettings(A);
        settings.Field("Port").Enter(PortNew.ToString());
        settings.Tab("Memory");
        if (!settings.Option("Limit the memory Redis may use").Checked)
            settings.Option("Limit the memory Redis may use").Click();
        settings.Field("At most").Enter("300");
        settings.Field("Redis should").Choose("Remove the keys used least recently");
        settings.Tab("General");
        settings.Field("Number of databases").Enter("20");

        // Back from the review: everything typed is still there.
        settings.Button("Save...").Click();
        var review = app.Dialog("Review the changes");
        report.Picture("window-review");
        review.Button("Back").Click();
        review.ExpectClosed();
        Expect.Same("20", settings.Field("Number of databases").Value, "The number of databases after Back");

        Save(settings, A, r =>
        {
            var lines = r.All().Where(e => e.Kind is Kind.ListItem or Kind.DataItem).Select(e => e.Name).ToList();
            foreach (var expected in new[] { "Port", "Memory limit", "When the limit is reached", "Number of databases" })
                Expect.That(lines.Contains(expected), $"The review doesn't list \"{expected}\"; it lists: {string.Join(", ", lines)}");
        });
        app.WaitFor(A, "Running", "Responding");
        Expect.Same(PortNew.ToString(), app.Row(A).Port, "The port in the list");
        var redis = new Redis(PortNew, null);
        Expect.Same("still here", redis.Send("GET", "uitest:settings"), "The key after the change");
        Expect.Same((300L << 20).ToString(), redis.Config("maxmemory"), "maxmemory in Redis");
        Expect.Same("allkeys-lru", redis.Config("maxmemory-policy"), "maxmemory-policy in Redis");
        Expect.Same("20", redis.Config("databases"), "databases in Redis");
        Expect.That(File.ReadAllLines(Machine.ConfigFile(A)).Count(l => l.StartsWith("#", StringComparison.Ordinal)) >= comments - 5, "Comments in redis.conf got lost.");
    }

    [Test("Settings: wrong values are refused with a reason")]
    public void SettingsRefused()
    {
        machine.Ensure(A, PortA);
        machine.Ensure(B, PortB, running: false);
        app.WaitFor(A, "Running", "Responding");
        app.WaitFor(B, "Stopped");
        var settings = OpenSettings(A);
        void Refused(string reason)
        {
            Expect.Soon(() => !settings.Button("Save...").Enabled && settings.Text().Contains(reason), () => $"Save... is greyed out and the window says \"{reason}\" ({settings.Text()})", 5);
        }

        var port = settings.Field("Port").Value;
        settings.Field("Port").Enter(PortB.ToString());
        Refused($"already used by the Redis service \"{B}\"");
        settings.Field("Port").Enter(port);
        settings.Option("This PC and other computers on the network").Click();
        Refused("tick at least one address");
        settings.All().First(e => e.Name.StartsWith("All addresses of this PC", StringComparison.Ordinal)).Click();
        Refused("so it needs a password");
        settings.Option("This PC only (recommended)").Click();
        settings.Tab("Password");
        settings.Option("Require a password to connect").Click();
        Refused("enter a password");
        settings.Field("Password").Enter("short");
        Refused("at least 16 characters");
        settings.Field("Password").Enter("LongEnough-1234567");
        settings.Field("Type it again").Enter("LongEnough-7654321");
        Refused("not the same");
        settings.Option("Require a password to connect").Click();
        settings.Tab("Memory");
        if (!settings.Option("Limit the memory Redis may use").Checked)
            settings.Option("Limit the memory Redis may use").Click();
        settings.Field("At most").Enter("5");
        Refused("at least 16 MB");
        settings.Button("Cancel").Click();
        settings.ExpectClosed();
    }

    [Test("Settings: a generated password is needed afterwards, and taking it away works too")]
    public void Password()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var settings = OpenSettings(A);
        settings.Tab("Password");
        settings.Button("Generate a strong password").Click();
        var password = settings.Field("Password").Value;
        settings.Button("Copy").Click();
        Expect.Same(password, Clipboard(), "The password after Copy");
        Save(settings, A, review => Expect.That(!review.Text().Contains(password), "The review shows the password."));
        app.WaitFor(A, "Running", "Responding");
        var port = int.Parse(app.Row(A).Port);
        Expect.Contains("NOAUTH", new Redis(port, null).Send("PING"), "Redis's answer without the password");
        Expect.Same("PONG", new Redis(port, password).Send("PING"), "Redis's answer with the password");

        // Stopping and starting must work with a password, too.
        app.Use(A, "Restart");
        app.Dialog("Restart Redis service").Answer(OK);
        app.WaitFor(A, "Running", "Responding");

        settings = OpenSettings(A);
        settings.Tab("Password");
        settings.Option("Require a password to connect").Click();
        Save(settings, A);
        app.WaitFor(A, "Running", "Responding");
        Expect.Same("PONG", new Redis(port, null).Send("PING"), "Redis's answer without a password");
    }

    [Test("Settings: turning on the change log keeps every key")]
    public void ChangeLog()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var redis = Redis.Of(A);
        for (var i = 0; i < 50; i++)
            redis.Send("SET", "uitest:log:" + i, "value " + i);
        var keys = redis.Send("DBSIZE");
        var settings = OpenSettings(A);
        settings.Tab("Saving data");
        settings.Option("Snapshots and a change log (safest)").Click();
        Save(settings, A);
        app.WaitFor(A, "Running", "Responding");
        redis = Redis.Of(A);
        Expect.Same("yes", redis.Config("appendonly"), "appendonly in Redis");
        Expect.Same(keys, redis.Send("DBSIZE"), "The number of keys");
    }

    [Test("Undo: if Redis can't start with new settings, the old ones and the data come back")]
    public void FailedSaveIsUndone()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        Redis.Of(A).Send("SET", "uitest:undo", "still here");
        var port = app.Row(A).Port;
        var before = File.ReadAllBytes(Machine.ConfigFile(A));
        var command = Machine.CommandLine(A);
        var description = Machine.Description(A);
        var settings = OpenSettings(A);
        settings.Field("Port").Enter(PortTaken.ToString());
        settings.Tab("General");
        settings.Field("Number of databases").Enter("30");
        settings.Button("Save...").Click();
        var review = app.Dialog("Review the changes");
        // Now another program takes the new port, after all checks passed.
        var taken = Occupy(PortTaken);
        try
        {
            review.Button("Save").Click();
            var result = app.Dialog("Settings: " + A, 240);
            Layout.Check(result);
            report.Picture("window-save-undone");
            Expect.Contains("they were undone", result.Text(), "The result");
            Expect.Contains($"Port {PortTaken} is already used by another program", result.Text(), "The result");
            Expect.Soon(() => app.Row(A).Status == "Running", () => $"the list behind the result shows that {A} runs again ({app.FindRow(A)})", 10);
            result.Button("Close").Click();
            result.ExpectClosed();
        }
        finally
        {
            taken.Stop();
        }
        app.WaitFor(A, "Running", "Responding");
        Expect.Same(port, app.Row(A).Port, "The port in the list");
        Expect.Same(command, Machine.CommandLine(A), "The service's command line");
        Expect.That(before.SequenceEqual(File.ReadAllBytes(Machine.ConfigFile(A))), "redis.conf is not the same as before.");
        Expect.Same("still here", Redis.Of(A).Send("GET", "uitest:undo"), "The key after the undo");
        Expect.Same(description, Machine.Description(A), "The service's description");
    }

    [Test("Undo: a backup brings the earlier settings back")]
    public void RestoreBackup()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        Redis.Of(A).Send("SET", "uitest:backup", "still here");
        var databases = Redis.Of(A).Config("databases");
        var settings = OpenSettings(A);
        settings.Tab("General");
        settings.Field("Number of databases").Enter("42");
        Save(settings, A);
        app.WaitFor(A, "Running", "Responding");
        Expect.Same("42", Redis.Of(A).Config("databases"), "databases after the change");

        settings = OpenSettings(A);
        settings.Button("Restore a backup...").Click();
        var backups = app.Dialog("Restore a backup");
        Layout.Check(backups);
        report.Picture("window-backups");
        backups.Button("Restore...").Click(); // the newest is selected
        var review = app.Dialog("Review the changes");
        review.Button("Save").Click();
        CloseResult(A, "Settings saved");
        app.WaitFor(A, "Running", "Responding");
        Expect.Same(databases, Redis.Of(A).Config("databases"), "databases after restoring the backup");
        Expect.Same("still here", Redis.Of(A).Send("GET", "uitest:backup"), "The key after restoring the backup");
    }

    [Test("Settings: a file changed by someone else meanwhile is not overwritten")]
    public void ChangedMeanwhile()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var settings = OpenSettings(A);
        settings.Tab("General");
        settings.Field("Number of databases").Enter("50");
        File.AppendAllText(Machine.ConfigFile(A), "\r\n# changed by someone else\r\n");
        var theirs = File.ReadAllBytes(Machine.ConfigFile(A));
        Save(settings, A, expected: "changed by someone else");
        Expect.That(theirs.SequenceEqual(File.ReadAllBytes(Machine.ConfigFile(A))), "The other person's change was overwritten.");
        app.WaitFor(A, "Running", "Responding");
    }

    [Test("Settings: the service is removed while they are open: a clear message, no crash")]
    public void RemovedMeanwhile()
    {
        machine.Ensure(B, PortB, running: false);
        app.WaitFor(B, "Stopped");
        var settings = OpenSettings(B);
        settings.Tab("General");
        settings.Field("Number of databases").Enter("50");
        machine.Remove(B);
        Save(settings, B, expected: "does not exist any more");
        Expect.Soon(() => app.FindRow(B) == null, $"{B} disappears from the list");
    }

    #endregion

    #region Access, menus, list

    [Test("Access: a blocked data folder is noticed and fixed with one click")]
    public void AccessFixed()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        // As if someone had tidied up the permissions: only administrators and Windows itself are left.
        Machine.Run("icacls.exe", $"\"{Machine.DataFolder(A)}\" /inheritance:d /T");
        Machine.Run("icacls.exe", $"\"{Machine.DataFolder(A)}\" /remove:g \"NT SERVICE\\{A}\" *S-1-5-32-545 *S-1-3-0 /T");
        var isFixed = false;
        try
        {
            app.Select(A);
            Keyboard.Press(Keys.F5);
            Expect.Soon(() => app.Row(A).Redis.Contains("access problem"), "the list shows the access problem", 40);
            // Said at the end, so that a layout problem doesn't keep the fix from being tested.
            var problems = Layout.Problems(Main);
            var show = Main.Button("Show and fix...");
            var bar = WindowRect(ParentOf(show.Handle)).Height;
            if (bar > 2.5 * show.Bounds.Height)
                problems.Add($"the bar with the warning is {bar} pixels high, its button only {show.Bounds.Height}");
            report.Picture("window-access-problem");
            Main.Button("Show and fix...").Click();
            var access = app.Dialog("Access: " + A);
            Layout.Check(access);
            report.Picture("window-access");
            access.Button("Fix access").Click();
            access.ExpectClosed(); // the result has the same title
            var result = app.Dialog("Access: " + A, 60);
            Expect.Contains("can now use all files", result.Text(), "The result of the fix");
            result.Button("Close").Click();
            result.ExpectClosed();
            app.WaitFor(A, "Running", "Responding");
            Expect.Same("OK", Redis.Of(A).Send("SAVE"), "Redis's answer to SAVE after the fix");
            isFixed = true;
            Expect.That(problems.Count == 0, $"With the access problem showing, not everything fits: {string.Join("; ", problems)}.");
        }
        finally
        {
            // The next tests need the folder, also if Redis Manager didn't fix it.
            // Twice: with (OI)(CI), icacls leaves out the files that are already there.
            if (!isFixed)
            {
                Machine.Run("icacls.exe", $"\"{Machine.DataFolder(A)}\" /grant \"NT SERVICE\\{A}:(OI)(CI)M\" /T");
                Machine.Run("icacls.exe", $"\"{Machine.DataFolder(A)}\\*\" /grant \"NT SERVICE\\{A}:M\" /T");
            }
        }
    }

    [Test("Open menu: Notepad opens the config file; lines that don't apply are greyed out")]
    public void OpenMenu()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var before = Process.GetProcessesByName("notepad").Select(p => p.Id).ToList();
        app.Menu(A, "Open", "Config file (Notepad)");
        Process? notepad = null;
        Expect.Soon(() => (notepad = Process.GetProcessesByName("notepad").FirstOrDefault(p => !before.Contains(p.Id))) != null, "Notepad opens");
        Expect.Soon(() => { notepad!.Refresh(); return notepad.MainWindowTitle.Contains("redis.conf"); }, "Notepad shows redis.conf");
        notepad!.Kill();
        app.Use(A, "Open");
        Expect.That(!app.MenuLine("Redis log file (Notepad)").Enabled, "\"Redis log file\" is active, although this service has none.");
        Keyboard.Press(Keys.Escape);
        // The same actions on a right click.
        app.Row(A).Element.Click(right: true);
        Expect.That(app.MenuLine("Stop").Enabled && !app.MenuLine("Start").Enabled, "The right-click menu doesn't follow the state of the service.");
        Keyboard.Press(Keys.Escape);
        app.ExpectNoDialog();
    }

    [Test("List: sorting and refreshing keep the selected service; events show for it")]
    public void List()
    {
        machine.Ensure(A, PortA);
        machine.Ensure(B, PortB, running: false);
        app.WaitFor(B, "Stopped");
        app.Select(B);
        foreach (var column in new[] { "Port", "Port", "Status", "Service" })
        {
            Main.Get(column, Kind.HeaderItem, Kind.Button).Click();
            Expect.That(app.Row(B).Element.Selected, $"{B} is not selected any more after sorting by {column}.");
        }
        Keyboard.Press(Keys.F5);
        Thread.Sleep(4000); // one automatic refresh, too
        Expect.That(app.Row(B).Element.Selected, $"{B} is not selected any more after a refresh.");
        app.Select(A);
        Main.Tab("Recent events");
        Expect.Soon(() => Main.All().Count(e => e.Kind is Kind.ListItem or Kind.DataItem && e.Name.StartsWith("20", StringComparison.Ordinal)) > 0, "events are listed", 20);
        Expect.That(!Main.All().Any(e => e.Name.StartsWith("Category:", StringComparison.Ordinal)), "The events show technical lines instead of what happened.");
        Layout.Check(Main);
        report.Picture("window-events");
        Main.Tab("Details");
        Expect.Soon(() => Main.Text().Contains($"port {app.Row(A).Port}") || Main.Text().Contains(":" + app.Row(A).Port), "the details show the port");
    }

    [Test("Details: stay scrolled where they are while the service restarts and the list refreshes")]
    public void DetailsKeepTheirPlace()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        app.Select(A);
        Main.Tab("Details");
        Panel(out var before);
        Expect.That(before == 0, $"The details of a service that was just selected start {before} pixels down.");
        ScrollDown(Panel(out _), 6);
        Expect.Soon(() => { Panel(out before); return before > 0; }, "the details scroll down", 5);

        app.Use(A, "Restart");
        app.Dialog("Restart Redis service").Answer(OK);
        Expect.Soon(() => app.Row(A).Status == "Restarting...", "the list shows the restart", 5);
        app.WaitFor(A, "Running", "Responding");
        Thread.Sleep(6000); // at least one more refresh of the list
        Panel(out var after);
        Expect.Same(before, after, "How far the details are scrolled down");

        // The part of the page that scrolls; found again each time, as the lines are made new.
        IntPtr Panel(out int scrolled)
        {
            var panel = ParentOf(Main.All().First(e => e.Kind == Kind.Text && e.Name == "Description").Handle);
            while (!HasStyle(panel, WS_VSCROLL))
            {
                Expect.That(panel != Main.Handle && panel != IntPtr.Zero, "The details have no scroll bar.");
                panel = ParentOf(panel);
            }
            Expect.That(ScrollRange(panel, out scrolled, out _), "Windows doesn't know how far the details are scrolled.");
            return panel;
        }
    }

    [Test("Small window: with the smallest size, nothing is covered or lost")]
    public void SmallestSize()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var size = WindowRect(Main.Handle);
        try
        {
            Resize(Main.Handle, 100, 100); // the window stops at its smallest size
            Thread.Sleep(500);
            Layout.Check(Main);
            report.Picture("window-smallest");
        }
        finally
        {
            Resize(Main.Handle, size.Width, size.Height);
        }
    }

    [Test("Small screens: every window fits at 1280 x 720 and 1024 x 768")]
    public void SmallScreens()
    {
        machine.Ensure(A, PortA);
        var size = ScreenSize();
        var problems = new List<string>();
        try
        {
            foreach (var screen in new[] { new[] { 1280, 720 }, new[] { 1024, 768 } })
            {
                if (!SetScreenSize(screen[0], screen[1]))
                    continue;
                app.Stop();
                app.Start();
                var where = $"{screen[0]}x{screen[1]}";
                void Look(Dialog window, string page, params string[] alwaysInView)
                {
                    problems.AddRange(Layout.Problems(window, alwaysInView).Select(p => $"{where}, \"{window.Title}\"{(page == "" ? "" : ", " + page)}: {p}"));
                    report.Picture($"screen-{where}-{(window.Title.Split(':')[0] + " " + page).Trim().Replace(" ", "-").ToLowerInvariant()}");
                }
                app.WaitFor(A, "Running", "Responding");
                Look(Main, "");
                Keyboard.Press(Keys.N, Keys.ControlKey);
                Look(app.Dialog("Add a Redis service"), "", "Install", "Cancel");
                Keyboard.Press(Keys.Escape);
                app.Reset();
                app.Select(A);
                Keyboard.Press(Keys.E, Keys.ControlKey);
                var settings = app.Dialog("Redis settings: " + A);
                foreach (var tab in SettingsPages)
                {
                    settings.Tab(tab);
                    Look(settings, tab, "Save...", "Cancel");
                }
                Keyboard.Press(Keys.Escape);
                app.Reset();
            }
        }
        finally
        {
            SetScreenSize(size.Width, size.Height);
            app.Stop();
            app.Start();
        }
        Expect.That(problems.Count == 0, string.Join("\n", problems));
    }

    #endregion

    #region Impatience, closing, removing

    [Test("Impatient user: 90 seconds of fast, random clicking breaks nothing")]
    public void Impatient()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        Redis.Of(A).Send("SET", "uitest:impatient", "still here");
        Redis.Of(A).Send("SAVE");
        var seed = Environment.TickCount;
        var random = new Random(seed);
        var done = new List<string>();
        var watch = Stopwatch.StartNew();
        try
        {
            while (watch.Elapsed.TotalSeconds < 90)
            {
                app.ExpectHealthy();
                var open = app.Dialogs().FirstOrDefault(d => IsWindowEnabled(d.Handle));
                if (open != null)
                {
                    done.Add("answer " + open.Title);
                    if (open.IsMessageBox)
                        open.Answer(random.Next(3) == 0 ? Cancel : OK);
                    else
                        Keyboard.Press(Keys.Escape);
                    Thread.Sleep(random.Next(200));
                    continue;
                }
                if (!IsWindowEnabled(Main.Handle) || app.FindRow(A) == null)
                {
                    Thread.Sleep(100);
                    continue;
                }
                if (!app.Row(A).Element.Selected)
                    app.Select(A);
                switch (random.Next(8))
                {
                    case 0: Try("Start"); break;
                    case 1: Try("Stop"); break;
                    case 2: Try("Restart"); break;
                    case 3: Try("Settings..."); break;
                    case 4: Try("Access..."); break;
                    case 5: Try("Refresh"); break;
                    case 6: Main.Tab(random.Next(2) == 0 ? "Details" : "Recent events"); done.Add("tab"); break;
                    default: Keyboard.Press(Keys.F5); done.Add("F5"); break;
                }
                Thread.Sleep(random.Next(300));
            }
        }
        catch (Exception ex)
        {
            throw new CheckFailedException($"{ex.Message}\n(seed {seed}; the last clicks: {string.Join(", ", done.Skip(Math.Max(0, done.Count - 12)))})");
        }
        app.Reset();
        Main.Tab("Details");
        Expect.Soon(() => app.Row(A).Status is "Running" or "Stopped", () => $"{A} comes to rest ({app.FindRow(A)})", 90);
        machine.Ensure(A, PortA);
        Expect.Same("still here", Redis.Of(A).Send("GET", "uitest:impatient"), "The key after all that");
        report.Line($"      ({done.Count} actions, seed {seed})");

        void Try(string name)
        {
            done.Add(name);
            var button = Main.Find(name, Kind.Button, Kind.MenuItem, Kind.SplitButton);
            if (button == null)
                return;
            if (RootAt(button.Centre) == Main.Handle)
                button.ClickAnyway(random.Next(1, 4));
        }
    }

    [Test("Opening windows again and again doesn't use up Windows' resources")]
    public void NoLeaks()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        int Used() => GetGuiResources(app.Process.Handle, 0) + GetGuiResources(app.Process.Handle, 1);
        void OpenAndClose(int times)
        {
            for (var i = 0; i < times; i++)
            {
                app.Select(A);
                Keyboard.Press(Keys.E, Keys.ControlKey);
                app.Dialog("Redis settings: " + A);
                Keyboard.Press(Keys.Escape);
                Expect.Soon(() => app.Dialogs().Count == 0, "the settings close");
                Keyboard.Press(Keys.N, Keys.ControlKey);
                app.Dialog("Add a Redis service");
                Keyboard.Press(Keys.Escape);
                Expect.Soon(() => app.Dialogs().Count == 0, "the Add window closes");
            }
        }
        OpenAndClose(5); // things made once and kept
        var before = Used();
        OpenAndClose(15);
        var after = Used();
        report.Line($"      (GDI and user objects: {before} before, {after} after 30 more windows)");
        // Windows' limit is 10,000 of each per program; the garbage collector may lag behind.
        Expect.That(after - before < 600, $"30 windows left {after - before} graphics objects behind.");
    }

    [Test("Closing while it works asks first; No keeps it open, Yes closes it once Redis runs again")]
    public void CloseWhileBusy()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        var run = Redis.Of(A).RunId;

        Dialog CloseDuringRestart()
        {
            app.Use(A, "Restart");
            app.Dialog("Restart Redis service").Answer(OK);
            // Not before the work has begun: a close sent in the same instant as the answer comes too early.
            Expect.Soon(() => app.Row(A).Status == "Restarting...", () => $"the list shows that {A} restarts ({app.FindRow(A)})", 5);
            PostClose(Main.Handle);
            var question = app.Dialog("Redis Manager", 3);
            Expect.Contains("Still working on", question.Text(), "The question");
            Expect.Contains("has to finish this first", question.Text(), "The question");
            return question;
        }

        CloseDuringRestart().Answer(No);
        app.WaitFor(A, "Running", "Responding");
        app.ExpectNoDialog(2);
        Expect.That(app.Running, "Redis Manager closed although the answer was No.");
        var second = Redis.Of(A).RunId;
        Expect.That(second != run, "Redis was not restarted.");

        CloseDuringRestart().Answer(Yes);
        Expect.Soon(() => !app.Running, "Redis Manager closes by itself after the answer Yes", 60);
        Expect.Same(ServiceControllerStatus.Running, Machine.Status(A), "The service after Redis Manager closed itself");
        Expect.Same("PONG", Redis.Of(A).Send("PING"), "Redis's answer after Redis Manager closed itself");
        Expect.That(Redis.Of(A).RunId != second, "Redis was not restarted.");
        app.Start();
    }

    [Test("Remove: Enter alone removes nothing; Yes removes the service and keeps the files")]
    public void Remove()
    {
        machine.Ensure(A, PortA);
        app.WaitFor(A, "Running", "Responding");
        app.Select(A);
        Keyboard.Press(Keys.Delete);
        var question = app.Dialog("Remove Redis service");
        Expect.Contains(A, question.Text(), "The question");
        Keyboard.Press(Keys.Enter);
        question.ExpectClosed();
        app.ExpectNoDialog(2);
        Expect.That(Machine.Exists(A), "Enter alone removed the service: \"No\" must be the default.");

        app.Use(A, "Remove...");
        app.Dialog("Remove Redis service").Answer(Yes);
        var result = app.Dialog("Remove: " + A, 120);
        Layout.Check(result);
        Expect.Contains("removed", result.Text(), "The result of Remove");
        result.Button("Close").Click();
        result.ExpectClosed();
        Expect.Soon(() => app.FindRow(A) == null, $"{A} disappears from the list");
        Expect.That(!Machine.Exists(A), "The service is still in Windows.");
        Expect.That(File.Exists(Machine.ConfigFile(A)) && Directory.EnumerateFiles(Machine.DataFolder(A)).Any(), "Files were deleted.");
    }

    [Test("Redis Manager closes when nothing is going on")]
    public void Close()
    {
        PostClose(Main.Handle);
        Expect.Soon(() => !app.Running, "Redis Manager closes");
        app.Start();
    }

    #endregion

    /// <summary>The text on the clipboard; Windows wants a thread of a special kind for that.</summary>
    private static string Clipboard()
    {
        var text = "";
        var thread = new Thread(() =>
        {
            try { text = System.Windows.Forms.Clipboard.GetText(); }
            catch (Exception) { /* held by another program: empty */ }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return text;
    }
}
