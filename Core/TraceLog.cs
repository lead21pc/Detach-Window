namespace FoldCall.Core;

/// <summary>
/// Lines for finding out why something did not happen, written only when the variable names a file, as the UI tests do.
/// The user's own runs write nothing.
/// </summary>
public static class TraceLog
{
    public const string Variable = "FOLDCALL_TRACE";

    private static readonly string? FilePath = Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } path ? path : null;
    private static readonly object Sync = new();

    public static bool IsOn => FilePath is not null;

    public static void Line(string text)
    {
        if (FilePath is null)
            return;
        lock (Sync)
        {
            try
            {
                File.AppendAllText(FilePath, $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Tracing must never get in the way.
            }
        }
    }
}
