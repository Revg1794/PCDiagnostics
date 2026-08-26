using System.Text.Json;
using System.Text.Json.Serialization;
using PCDiagnostics.Core.Models;

namespace PCDiagnostics.Core.Reporting;

public static class JsonReportExporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Export(ScanReport report, string filePath)
    {
        var json = JsonSerializer.Serialize(report, Options);
        File.WriteAllText(filePath, json);
    }
}
