namespace RedisManager.Services;

/// <summary>An operation could not be done; the message says why, for the user.</summary>
internal sealed class OperationFailedException(string message, string? details = null) : Exception(message)
{
    /// <summary>Program output or other detail, shown under the message.</summary>
    public string? Details { get; } = details;
}

/// <summary>What an operation did, for the user.</summary>
internal sealed class OperationResult(string message, string? warning = null, string? details = null)
{
    public string Message { get; } = message;
    public string? Warning { get; } = warning;
    public string? Details { get; } = details;
}

/// <summary>Error texts for people.</summary>
internal static class ErrorText
{
    /// <summary>The message of an exception and of the ones inside it (ServiceController wraps the Windows error): "a: b."</summary>
    public static string Describe(Exception ex)
    {
        var messages = new List<string>();
        for (var e = ex; e != null; e = e.InnerException)
        {
            var message = e.Message.TrimEnd('.');
            if (!messages.Contains(message))
                messages.Add(message);
        }
        return string.Join(": ", messages) + ".";
    }
}
