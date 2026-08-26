using System.Net;
using System.Text;
using PCDiagnostics.Core.Models;
using PCDiagnostics.Core;

namespace PCDiagnostics.Core.Reporting;

public static class HtmlReportExporter
{
    public static void Export(ScanReport report, string filePath)
    {
        File.WriteAllText(filePath, Build(report), Encoding.UTF8);
    }

    public static string Build(ScanReport report)
    {
        var sb = new StringBuilder();
        var scoreColor = report.HealthScore >= 80 ? "#2e7d32" : report.HealthScore >= 50 ? "#e6a700" : "#c62828";

        sb.Append($$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>{{Branding.CompanyName}} — PC Diagnostics Report — {{Enc(report.MachineName)}}</title>
        <style>
          body { font-family: Segoe UI, Arial, sans-serif; margin: 0; padding: 2rem; background: #f4f5f7; color: #1a1a1a; }
          .card { background: #fff; border-radius: 10px; padding: 1.5rem 2rem; margin-bottom: 1.25rem; box-shadow: 0 1px 3px rgba(0,0,0,0.08); }
          .masthead { display: flex; align-items: baseline; justify-content: space-between; margin-bottom: 1.25rem; }
          .masthead .company { font-size: 1.1rem; font-weight: 700; color: #2563EB; }
          .masthead .product { color: #555; font-size: 0.9rem; }
          footer { text-align: center; color: #888; font-size: 0.8rem; margin: 1.5rem 0; }
          h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
          .meta { color: #555; font-size: 0.9rem; }
          .meta div { margin: 0.15rem 0; }
          .score { text-align: center; }
          .score .num { font-size: 3rem; font-weight: 700; color: {{scoreColor}}; }
          .score .label { color: #555; }
          .summary { display: flex; gap: 1rem; justify-content: center; margin-top: 0.5rem; }
          .pill { padding: 0.2rem 0.7rem; border-radius: 999px; font-size: 0.85rem; font-weight: 600; }
          .pill.ok { background: #e6f4ea; color: #2e7d32; }
          .pill.warn { background: #fff4e0; color: #a15c00; }
          .pill.crit { background: #fdecea; color: #c62828; }
          h2 { font-size: 1.05rem; margin: 0 0 0.75rem; border-bottom: 1px solid #eee; padding-bottom: 0.4rem; }
          .item { display: flex; gap: 0.75rem; padding: 0.5rem 0; border-bottom: 1px solid #f0f0f0; }
          .item:last-child { border-bottom: none; }
          .badge { flex: 0 0 auto; width: 0.65rem; height: 0.65rem; border-radius: 50%; margin-top: 0.35rem; }
          .badge.Ok { background: #2e7d32; }
          .badge.Info { background: #9aa0a6; }
          .badge.Warning { background: #e6a700; }
          .badge.Critical { background: #c62828; }
          .item .name { font-weight: 600; }
          .item .msg { color: #333; }
          .item .rec { color: #555; font-size: 0.9rem; margin-top: 0.2rem; }
          .item .rec::before { content: "→ "; }
          @media print { body { background: #fff; } .card { box-shadow: none; border: 1px solid #ddd; } }
        </style>
        </head>
        <body>
        """);

        sb.Append($"""
        <div class="masthead">
          <span class="company">{Enc(Branding.CompanyName)}</span>
          <span class="product">PC Diagnostics</span>
        </div>
        <div class="card">
          <h1>PC Diagnostics Report</h1>
          <div class="meta">
            <div><strong>Machine:</strong> {Enc(report.MachineName)}</div>
            <div><strong>Client:</strong> {Enc(report.ClientName)}</div>
            <div><strong>Technician:</strong> {Enc(report.TechnicianName)}</div>
            <div><strong>Scan date:</strong> {report.StartedAt:yyyy-MM-dd HH:mm}</div>
            <div><strong>Duration:</strong> {(report.CompletedAt - report.StartedAt).TotalSeconds:F0}s</div>
          </div>
        </div>
        <div class="card score">
          <div class="num">{report.HealthScore}</div>
          <div class="label">Health Score / 100</div>
          <div class="summary">
            <span class="pill crit">{report.CriticalCount} Critical</span>
            <span class="pill warn">{report.WarningCount} Warning</span>
            <span class="pill ok">{report.OkCount} OK</span>
          </div>
        </div>
        """);

        foreach (var group in report.Results.GroupBy(r => r.Category))
        {
            sb.Append($"""<div class="card"><h2>{Enc(group.Key)}</h2>""");
            foreach (var item in group.OrderBy(SeveritySortKey))
            {
                sb.Append($"""
                <div class="item">
                  <div class="badge {item.Severity}"></div>
                  <div>
                    <div class="name">{Enc(item.Name)}</div>
                    <div class="msg">{Enc(item.Message)}</div>
                """);
                if (!string.IsNullOrWhiteSpace(item.Recommendation))
                {
                    sb.Append($"""<div class="rec">{Enc(item.Recommendation)}</div>""");
                }
                sb.Append("</div></div>");
            }
            sb.Append("</div>");
        }

        sb.Append($"""<footer>Generated by {Enc(Branding.CompanyName)} — PC Diagnostics</footer>""");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static int SeveritySortKey(DiagnosticResult r) => r.Severity switch
    {
        Severity.Critical => 0,
        Severity.Warning => 1,
        Severity.Info => 2,
        Severity.Ok => 3,
        _ => 4
    };

    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
}
