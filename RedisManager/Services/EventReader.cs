using System.Diagnostics.Eventing.Reader;

namespace RedisManager.Services;

internal sealed class EventEntry
{
    public DateTime Time { get; set; }
    public string Level { get; set; } = "";
    public int Id { get; set; }
    public string Source { get; set; } = "";
    public string Message { get; set; } = "";
}

/// <summary>
/// Recent Windows events about a Redis service: the "Redis" source in the
/// Application log (written by RedisService.exe, shared by every Redis
/// service on the PC) and the Service Control Manager's events for the
/// service in the System log (started, stopped, crashed).
/// </summary>
internal static class EventReader
{
    public const string RedisSource = "Redis";

    public static List<EventEntry> Recent(RedisServiceInfo service, int max)
    {
        var entries = new List<EventEntry>();
        Read("Application", $"*[System[Provider[@Name='{RedisSource}']]]", max, entries);
        if (service.DisplayName.IndexOf('\'') < 0 && service.Name.IndexOf('\'') < 0)
        {
            // The Service Control Manager names the service by its display
            // name in most events and by its name in some.
            Read("System",
                $"*[System[Provider[@Name='Service Control Manager']] and (EventData[Data='{service.DisplayName}'] or EventData[Data='{service.Name}'])]",
                max, entries);
        }
        return entries.OrderByDescending(e => e.Time).Take(max).ToList();
    }

    private static void Read(string log, string query, int max, List<EventEntry> entries)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true });
            for (var i = 0; i < max; i++)
            {
                using var record = reader.ReadEvent();
                if (record == null)
                    break;
                entries.Add(new EventEntry
                {
                    Time = record.TimeCreated ?? DateTime.MinValue,
                    Level = LevelName(record),
                    Id = record.Id,
                    Source = record.ProviderName,
                    Message = Message(record)
                });
            }
        }
        catch (EventLogNotFoundException)
        {
            // The "Redis" source was never registered: no events yet.
        }
        catch (EventLogException) when (log == "System")
        {
            // A service name the query can't express: show the Redis events only.
        }
    }

    private static string LevelName(EventRecord record) => record.Level switch
    {
        1 => "Critical",
        2 => "Error",
        3 => "Warning",
        4 or 0 => "Information",
        5 => "Verbose",
        _ => record.Level?.ToString() ?? ""
    };

    private static string Message(EventRecord record)
    {
        try
        {
            var text = record.FormatDescription();
            if (!string.IsNullOrWhiteSpace(text))
                return EventText.Clean(text);
        }
        catch (Exception)
        {
            // No message file for the source: fall back to the raw data.
        }
        return string.Join(" ", record.Properties.Select(p => Convert.ToString(p.Value)).Where(v => !string.IsNullOrWhiteSpace(v)));
    }
}
