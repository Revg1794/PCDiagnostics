using System.IO;

namespace PCDiagnostics.Agent;

/// <summary>Appends timestamped lines to a local log file, trimmed to the most recent lines so it
/// never grows unbounded on a machine no one is watching.</summary>
public static class AgentLog
{
    private const int MaxLines = 1000;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "agent-log.txt");

    public static void Write(string message)
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath)!;
            Directory.CreateDirectory(dir);

            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} {message}";
            File.AppendAllLines(FilePath, [line]);

            TrimIfNeeded();
        }
        catch
        {
            // Logging must never crash the agent.
        }
    }

    private static void TrimIfNeeded()
    {
        var lines = File.ReadAllLines(FilePath);
        if (lines.Length <= MaxLines) return;

        File.WriteAllLines(FilePath, lines[^MaxLines..]);
    }
}
