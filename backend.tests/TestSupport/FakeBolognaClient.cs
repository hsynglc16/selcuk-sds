using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests.TestSupport;

internal sealed class FakeBolognaClient : IBolognaClient
{
    public string? ListHtml { get; set; }
    public Dictionary<string, string> Details { get; } = new();
    public HashSet<string> FailingDetails { get; } = new();
    public bool ListUnavailable { get; set; }
    public int DetailCalls;

    public Task<string> GetCourseListHtmlAsync(string programId, CancellationToken ct) =>
        ListUnavailable ? throw new BolognaUnavailableException("down") : Task.FromResult(ListHtml ?? string.Empty);

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct)
    {
        Interlocked.Increment(ref DetailCalls);
        if (FailingDetails.Contains(bolognaCourseId)) throw new BolognaUnavailableException("detail down");
        return Task.FromResult(Details.GetValueOrDefault(bolognaCourseId, "<html></html>"));
    }

    /// <summary>Minimal list page in the real site's structure.</summary>
    public static string List(params (int semester, string code, string name, string id, int ects, bool compulsory)[] rows)
    {
        var html = new System.Text.StringBuilder();
        foreach (var group in rows.GroupBy(r => r.semester))
        {
            html.Append($"<table><thead><tr><th colspan=\"8\">D&#246;nem {group.Key}</th></tr></thead><tbody>");
            foreach (var r in group)
            {
                html.Append($"<tr><td><b>{r.code}</b></td><td><a onclick=\"sDgetir('{r.id}')\">{r.name}</a></td>" +
                            $"<td><b>{r.ects}</b></td><td><label>{(r.compulsory ? "Normal Ders (Zorunlu)" : "Seçmeli Ders")}</label></td><td>X</td></tr>");
            }
            html.Append("</tbody></table>");
        }
        return html.ToString();
    }

    /// <summary>List page whose last column carries the coordinator ("Koordinatör Adı").</summary>
    public static string ListWithCoordinators(params (int semester, string code, string name, string id, int ects, bool compulsory, string coordinator)[] rows)
    {
        var html = new System.Text.StringBuilder();
        foreach (var group in rows.GroupBy(r => r.semester))
        {
            html.Append($"<table><thead><tr><th colspan=\"8\">D&#246;nem {group.Key}</th></tr></thead><tbody>");
            foreach (var r in group)
            {
                html.Append($"<tr><td><b>{r.code}</b></td><td><a onclick=\"sDgetir('{r.id}')\">{r.name}</a></td>" +
                            $"<td><b>{r.ects}</b></td><td><label>{(r.compulsory ? "Normal Ders (Zorunlu)" : "Seçmeli Ders")}</label></td>" +
                            $"<td>{r.coordinator}</td></tr>");
            }
            html.Append("</tbody></table>");
        }
        return html.ToString();
    }

    /// <summary>Detail page with the "Teorik Saati / Uygulama Saati" label, so the hours are parsed.</summary>
    public static string Detail(int theory, int practice, params string[] outcomes) =>
        "<table><tbody><tr><td>Teorik Saati / Uygulama Saati</td>" +
        $"<td><span class=\"arrowed-right\">{theory} / {practice}</span></td></tr></tbody></table>" +
        OutcomeTable(outcomes);

    /// <summary>Detail page without the hours label: hours are unknown (null).</summary>
    public static string DetailNoHours(params string[] outcomes) => OutcomeTable(outcomes);

    private static string OutcomeTable(string[] outcomes) =>
        "<table><thead><tr><th>DERS ÖĞRENİM ÇIKTILARI</th></tr></thead><tbody>" +
        string.Concat(outcomes.Select((o, i) => $"<tr><td>D.Ö.Ç.{i + 1}</td><td>{o}</td><td>İyi</td></tr>")) +
        "</tbody></table>";
}
