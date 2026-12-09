using System.Net;
using System.Text;

namespace SetupPack.Reporting;

public sealed record ReportRow(string Status, string Title, string Detail, string Before = "", string After = "");

public sealed record ReportSection(string Title, IReadOnlyList<ReportRow> Rows);

public sealed record RunReport(
    string Title,
    DateTime Date,
    IReadOnlyList<(string Key, string Value)> Machine,
    IReadOnlyList<(string Label, string Value)> Totals,
    IReadOnlyList<ReportSection> Sections,
    IReadOnlyList<string> Notes);

/// <summary>Self-contained HTML report (no external resources), light/dark aware, printable to PDF.</summary>
public static class HtmlReport
{
    public static string Render(RunReport r)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("""
            <!doctype html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <style>
            :root{--bg:#f6f7fb;--card:#fff;--fg:#14161f;--mut:#5d6478;--line:#e3e6ef;--ok:#14895a;--warn:#b7791f;--err:#c53030;--acc:#2f6bff}
            @media (prefers-color-scheme:dark){:root{--bg:#0f1117;--card:#181b24;--fg:#e8eaf2;--mut:#9aa1b5;--line:#2a2f3d;--ok:#3ecf8e;--warn:#f6ad55;--err:#fc8181;--acc:#6b9bff}}
            *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--fg);font:14px/1.5 "Segoe UI",system-ui,sans-serif;padding:24px 16px}
            main{max-width:1000px;margin:auto}h1{font-size:26px;margin:0 0 4px}h2{font-size:17px;margin:28px 0 10px}
            .mut{color:var(--mut)}.card{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:16px;overflow-x:auto}
            .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:12px;margin-top:16px}
            .tot{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:14px}.tot b{display:block;font-size:24px;color:var(--acc)}
            table{width:100%;border-collapse:collapse}td,th{text-align:left;padding:7px 8px;border-bottom:1px solid var(--line);vertical-align:top}th{color:var(--mut);font-weight:600;font-size:12px;text-transform:uppercase}
            .s{font-weight:600;white-space:nowrap}.ok{color:var(--ok)}.warn{color:var(--warn)}.err{color:var(--err)}code{font-size:12px;color:var(--mut)}
            dl{display:grid;grid-template-columns:max-content 1fr;gap:4px 16px;margin:0}dt{color:var(--mut)}
            </style>
            """);
        sb.Append("<title>").Append(E(r.Title)).Append("</title></head><body><main>");
        sb.Append("<h1>").Append(E(r.Title)).Append("</h1><div class=mut>").Append(r.Date.ToString("dd.MM.yyyy HH:mm")).Append(" · SetupPack</div>");
        sb.Append("<div class=grid>");
        foreach (var (label, value) in r.Totals)
        {
            sb.Append("<div class=tot><b>").Append(E(value)).Append("</b><span class=mut>").Append(E(label)).Append("</span></div>");
        }

        sb.Append("</div><h2>Sistem / System</h2><div class=card><dl>");
        foreach (var (k, v) in r.Machine)
        {
            sb.Append("<dt>").Append(E(k)).Append("</dt><dd style=margin:0>").Append(E(v)).Append("</dd>");
        }

        sb.Append("</dl></div>");
        foreach (var s in r.Sections.Where(s => s.Rows.Count > 0))
        {
            var hasDiff = s.Rows.Any(x => x.Before.Length > 0 || x.After.Length > 0);
            sb.Append("<h2>").Append(E(s.Title)).Append(" <span class=mut>(").Append(s.Rows.Count).Append(")</span></h2><div class=card><table><tr><th>Durum</th><th>Öğe</th><th>Detay</th>");
            if (hasDiff)
            {
                sb.Append("<th>Önce</th><th>Sonra</th>");
            }

            sb.Append("</tr>");
            foreach (var row in s.Rows)
            {
                var cls = StatusClass(row.Status);
                sb.Append("<tr><td class='s ").Append(cls).Append("'>").Append(E(row.Status)).Append("</td><td>").Append(E(row.Title)).Append("</td><td><code>").Append(E(row.Detail)).Append("</code></td>");
                if (hasDiff)
                {
                    sb.Append("<td><code>").Append(E(row.Before)).Append("</code></td><td><code>").Append(E(row.After)).Append("</code></td>");
                }

                sb.Append("</tr>");
            }

            sb.Append("</table></div>");
        }

        if (r.Notes.Count > 0)
        {
            sb.Append("<h2>Notlar / Notes</h2><div class=card><ul>");
            foreach (var n in r.Notes)
            {
                sb.Append("<li>").Append(E(n)).Append("</li>");
            }

            sb.Append("</ul></div>");
        }

        sb.Append("<p class=mut style=margin-top:24px>Tüm veriler yereldir; hiçbir veri internete gönderilmez. / All data stays local.</p></main></body></html>");
        return sb.ToString();
    }

    public static string StatusClass(string status) => status switch
    {
        _ when status.Contains('✓') || status.StartsWith("OK", StringComparison.Ordinal) => "ok",
        _ when status.Contains('✗') => "err",
        _ => "warn",
    };

    public static string Save(RunReport r, string dir)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"SetupPack-Rapor-{r.Date:yyyyMMdd-HHmmss}.html");
        File.WriteAllText(path, Render(r), Encoding.UTF8);
        return path;
    }
}
