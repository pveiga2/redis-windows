using System.Runtime.InteropServices;
using Xunit;

namespace RedisManager.Tests;

/// <summary>A test that only means something on Windows; skipped elsewhere.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            Skip = "Windows path rules; runs on Windows only.";
    }
}

/// <summary>A theory that only means something on Windows; skipped elsewhere.</summary>
public sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            Skip = "Windows path rules; runs on Windows only.";
    }
}
