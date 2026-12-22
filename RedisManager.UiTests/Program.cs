using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace RedisManager.UiTests;

internal static class Program
{
    private static int Main(string[] args)
    {
        string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        var package = Option("--package");
        var output = Option("--out");
        if (package == null || output == null || !args.Contains("--this-is-a-test-machine"))
        {
            Console.Error.WriteLine(
                "Clicks through RedisManager.exe by itself. It takes over mouse and keyboard and installs,\r\n" +
                "stops and removes Windows services (UiTest-*), so use it only on a test machine.\r\n\r\n" +
                "RedisManager.UiTests.exe --package <folder with RedisManager.exe> --out <folder for the results>\r\n" +
                "                         --this-is-a-test-machine [--only <part of a test's name>] [--dump]");
            return 2;
        }
        package = Path.GetFullPath(package);
        output = Path.GetFullPath(output);
        Directory.CreateDirectory(output);

        var report = new Report(output);
        var machine = new Machine(package);
        var app = new App(Path.Combine(package, "RedisManager.exe"));
        try
        {
            if (!Environment.UserInteractive || Process.GetCurrentProcess().SessionId == 0)
                throw new InvalidOperationException("There is no desktop here to click on. Run this in a signed-in Windows session.");
            Win32.PrepareDesktop();
            var size = Win32.ScreenSize();
            if ((size.Width < 1600 || size.Height < 900) && !Win32.SetScreenSize(1920, 1080))
                report.Line($"The screen stays at {size.Width} x {size.Height}.");
            size = Win32.ScreenSize();
            report.Line($"RedisManager.exe {FileVersionInfo.GetVersionInfo(Path.Combine(package, "RedisManager.exe")).FileVersion}, " +
                        $"{Environment.OSVersion.VersionString}, screen {size.Width} x {size.Height} at {Win32.ScalingPercent()}%");
            var left = machine.CleanUp();
            if (left.Length > 0)
                throw new InvalidOperationException("Left over from an earlier run and can't be removed: " + left);

            if (args.Contains("--dump"))
            {
                app.Start();
                machine.Ensure(Scenarios.A, Scenarios.PortA);
                app.Main.Button("Refresh").Click();
                Thread.Sleep(3000);
                File.WriteAllLines(Path.Combine(output, "elements.txt"), app.Main.All().Select(e => e + "\r\n      children: " + string.Join(" | ", e.Children().Select(c => $"{c.Kind} \"{c.Name}\""))));
                // The tests start without services and with a fresh list, as without --dump.
                app.Stop();
                left = machine.CleanUp();
                if (left.Length > 0)
                    throw new InvalidOperationException("Left over from the list of elements and can't be removed: " + left);
            }

            var others = Machine.OtherRedisServices();
            var only = Option("--only");
            foreach (var method in typeof(Scenarios).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).OrderBy(m => m.MetadataToken))
            {
                var name = method.GetCustomAttribute<TestAttribute>()?.Name;
                if (name == null || only != null && name.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                report.Run(name, () =>
                {
                    app.Reset();
                    try { method.Invoke(new Scenarios(app, machine, report), null); }
                    catch (TargetInvocationException ex) { throw ex.InnerException!; }
                    app.ExpectHealthy();
                });
            }
            report.Run("Other Redis services of this PC were left alone", () => Expect.Same(others, Machine.OtherRedisServices(), "The other Redis services"));
        }
        catch (Exception ex)
        {
            report.Broken(ex);
        }
        finally
        {
            app.Stop();
            try
            {
                var left = machine.CleanUp();
                report.Line(left.Length == 0 ? "Cleaned up: no test service or file is left." : "NOT cleaned up: " + left);
            }
            catch (Exception ex)
            {
                report.Line("NOT cleaned up: " + ex.Message);
            }
            report.Finish();
        }
        return report.Failures == 0 ? 0 : 1;
    }
}

/// <summary>A test, named after what a person would expect.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
