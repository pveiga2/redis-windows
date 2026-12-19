// Lets the C# compiler use "init" accessors (used by the shared
// RedisConnectionSettings) on .NET Framework, which lacks this marker type.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
