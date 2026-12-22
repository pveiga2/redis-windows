using System.Text.RegularExpressions;

namespace RedisManager.Services;

/// <summary>The text of a Windows event, as shown under "Recent events".</summary>
internal static class EventText
{
    // .NET puts these lines in front of every event RedisService.exe writes.
    private static readonly Regex Header = new(@"\ACategory: [^\n]*\n(EventId: [^\n]*\n)?\s*");

    /// <summary>The text without the technical lines at its start, so that its first line says what happened.</summary>
    public static string Clean(string text)
    {
        var message = Header.Replace(text, "").Trim();
        return message.Length > 0 ? message : text.Trim();
    }
}
