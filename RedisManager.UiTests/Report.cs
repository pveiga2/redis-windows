using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace RedisManager.UiTests;

/// <summary>results.txt while it runs, report.html at the end, a screenshot of every failure.</summary>
internal sealed class Report(string folder)
{
    private sealed class Result(string name, string? failure, double seconds, string? picture)
    {
        public string Name { get; } = name;
        public string? Failure { get; } = failure;
        public double Seconds { get; } = seconds;
        public string? Picture { get; } = picture;
    }

    private readonly List<Result> _results = [];
    private readonly List<string> _lines = [];
    public int Failures => _results.Count(r => r.Failure != null);

    public void Line(string text)
    {
        _lines.Add(text);
        Console.WriteLine(text);
        File.AppendAllText(Path.Combine(folder, "results.txt"), text + "\r\n");
    }

    public void Run(string name, Action test)
    {
        var watch = Stopwatch.StartNew();
        string? failure = null;
        string? picture = null;
        try
        {
            test();
        }
        catch (Exception ex)
        {
            failure = ex is CheckFailedException ? ex.Message : ex.ToString();
            picture = Picture($"failed-{_results.Count + 1:00}");
        }
        _results.Add(new Result(name, failure, watch.Elapsed.TotalSeconds, picture));
        Line($"{(failure == null ? "PASS" : "FAIL")}  {name} ({watch.Elapsed.TotalSeconds:0} s)" +
             (failure == null ? "" : $"\r\n      {failure.Replace("\n", "\n      ")}" + (picture != null ? $"\r\n      Screenshot: {picture}" : "")));
    }

    public string? Picture(string name)
    {
        try
        {
            Win32.Screenshot(Path.Combine(folder, name + ".png"));
            return name + ".png";
        }
        catch (Exception)
        {
            return null; // no desktop to photograph
        }
    }

    /// <summary>The run itself failed, outside of any test.</summary>
    public void Broken(Exception ex)
    {
        _results.Add(new Result("The test run", ex.Message, 0, null));
        Line("FAIL  The test run stopped: " + ex);
    }

    public void Finish()
    {
        Line($"{_results.Count - Failures} passed, {Failures} failed");
        string Html(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder("<!DOCTYPE html><meta charset=\"utf-8\"><title>Redis Manager: click tests</title>" +
            "<style>body{font:15px Segoe UI,sans-serif;margin:24px;max-width:1000px}td{padding:6px 10px;vertical-align:top;border-bottom:1px solid #ddd}" +
            ".ok{color:#1f9c48}.bad{color:#cf222e}pre{white-space:pre-wrap;font:13px Consolas}img{max-width:800px;border:1px solid #ccc}</style>");
        html.Append($"<h1>Redis Manager: {_results.Count - Failures} passed, {Failures} failed</h1><p>{Html(_lines.FirstOrDefault() ?? "")}</p><table>");
        foreach (var r in _results)
        {
            html.Append($"<tr><td class=\"{(r.Failure == null ? "ok\">passed" : "bad\">FAILED")}</td><td>{Html(r.Name)}");
            if (r.Failure != null)
                html.Append($"<pre>{Html(r.Failure)}</pre>");
            if (r.Picture != null)
                html.Append($"<a href=\"{r.Picture}\"><img src=\"{r.Picture}\"></a>");
            html.Append($"</td><td>{r.Seconds:0} s</td></tr>");
        }
        File.WriteAllText(Path.Combine(folder, "report.html"), html.Append("</table>").ToString(), Encoding.UTF8);
    }
}
