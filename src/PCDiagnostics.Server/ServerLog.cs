#if WINDOWS
using System.IO;

namespace PCDiagnostics.Server;

/// <summary>Appends timestamped lines to a local log file — the only reliable way to see a startup
/// crash on Windows, since a WinExe-subsystem app often has no visible console to print to, whether
/// launched by the Service Control Manager or run directly as .exe. Mirrors
/// PCDiagnostics.Agent's AgentLog.</summary>
public static class ServerLog
{
    private const int MaxLines = 1000;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FullstackITSolutions", "PCDiagnostics", "server-log.txt");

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
            // Logging must never crash the app further.
        }
    }

    private static void TrimIfNeeded()
    {
        var lines = File.ReadAllLines(FilePath);
        if (lines.Length <= MaxLines) return;

        File.WriteAllLines(FilePath, lines[^MaxLines..]);
    }
}
#endif
