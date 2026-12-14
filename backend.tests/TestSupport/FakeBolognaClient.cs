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

    /// <summary>Base addresses asked for by the explicit-address overload (System Admin connection test).</summary>
    public List<string> RequestedBaseUrls { get; } = new();

    public Task<string> GetCourseListHtmlAsync(string baseUrl, string programId, CancellationToken ct)
    {
        RequestedBaseUrls.Add(baseUrl);
        return GetCourseListHtmlAsync(programId, ct);
    }

    public Task<string> GetCourseDetailHtmlAsync(string programId, string bolognaCourseId, CancellationToken ct)
    {
        Interlocked.Increment(ref DetailCalls);
        if (FailingDetails.Contains(bolognaCourseId)) throw new BolognaUnavailableException("detail down");
        return Task.FromResult(Details.GetValueOrDefault(bolognaCourseId, "<html></html>"));
    }

    /// <summary>"Hakkında" pages by program id; a missing id gives an empty page, <see cref="FailingAbout"/> an outage.</summary>
    public Dictionary<string, string> About { get; } = new();
    public HashSet<string> FailingAbout { get; } = new();

    public Task<string> GetProgramAboutHtmlAsync(string programId, CancellationToken ct) =>
        FailingAbout.Contains(programId)
            ? throw new BolognaUnavailableException("about down")
            : Task.FromResult(About.GetValueOrDefault(programId, "<html></html>"));

    /// <summary>Minimal "Ders Planı" page in bolognayeni.selcuk.edu.tr's structure (no coordinator names).</summary>
    public static string List(params (int semester, string code, string name, string id, int ects, bool compulsory)[] rows) =>
        ListWithCoordinators(rows.Select(r => (r.semester, r.code, r.name, r.id, r.ects, r.compulsory, string.Empty)).ToArray());

    /// <summary>
    /// "Ders Planı" page: one card per class year ("N. Sınıf"), a season bar ("Güz/Bahar Dönemi") per semester and a
    /// Kod | Ders Adı | Koordinatör | AKTS | Tip | Dil table whose course links carry the detail key in <c>data-hash</c>.
    /// </summary>
    public static string ListWithCoordinators(params (int semester, string code, string name, string id, int ects, bool compulsory, string coordinator)[] rows)
    {
        var html = new System.Text.StringBuilder("<div class=\"card-body p-4 p-lg-5\">");
        foreach (var year in rows.GroupBy(r => (r.semester + 1) / 2).OrderBy(g => g.Key))
        {
            html.Append($"<div class=\"card mb-4\"><div class=\"card-header bg-primary\"><i class=\"fas fa-layer-group\"></i> {year.Key}. S&#305;n&#305;f</div><div class=\"card-body p-0\">");
            foreach (var group in year.GroupBy(r => r.semester).OrderBy(g => g.Key))
            {
                html.Append($"<div class=\"p-3 bg-light border-bottom\"><i class=\"fas fa-leaf\"></i> {(group.Key % 2 == 1 ? "Güz" : "Bahar")} Dönemi</div>");
                html.Append("<div class=\"table-responsive\"><table class=\"table\"><thead><tr><th>Kod</th><th>Ders Adı</th><th>Koordinatör</th>" +
                            "<th>AKTS</th><th>Tip</th><th>Dil</th></tr></thead><tbody>");
                foreach (var r in group)
                {
                    html.Append($"<tr><td class=\"ps-3 course-code\">{r.code}</td><td class=\"fw-bold\"><a href=\"javascript:void(0)\" " +
                                $"class=\"course-detail-trigger\" data-hash=\"{r.id}\"> {r.name} </a></td><td class=\"small\">{r.coordinator}</td>" +
                                $"<td class=\"text-center\">{r.ects}</td><td><span class=\"badge\">{(r.compulsory ? "Normal Ders (Zorunlu)" : "Seçmeli Ders")}</span></td>" +
                                "<td>TÜRKÇE</td></tr>");
                }
                html.Append("</tbody></table></div>");
            }
            html.Append("</div></div>");
        }
        return html.Append("</div>").ToString();
    }

    /// <summary>Detail fragment with the "Teorik Saati / Uygulama Saati" header, so the hours are parsed.</summary>
    public static string Detail(int theory, int practice, params string[] outcomes) =>
        DetailWithStaff(theory, practice, [], outcomes);

    /// <summary>Detail fragment with a "DERS ÖĞRETİM ÜYELERİ" table: (type, name) rows such as ("Koordinatör", "SEMA SERVİ").</summary>
    public static string DetailWithStaff(int theory, int practice, (string type, string name)[] staff, params string[] outcomes) =>
        "<div class=\"course-detail-container px-3\"><table class=\"table\"><tr class=\"bg-light\"><th>Dönem</th><th>Dersin Kodu</th>" +
        $"<th>Teorik Saati / Uygulama Saati</th><th>Dersin AKTS (ECTS)</th></tr><tr><td> 1 </td><td> X </td><td> {theory} / {practice} </td><td> 5 </td></tr></table>" +
        StaffTable(staff) + OutcomeTable(outcomes) + "</div>";

    /// <summary>Detail fragment without the hours header: hours are unknown (null).</summary>
    public static string DetailNoHours(params string[] outcomes) => OutcomeTable(outcomes);

    private static string StaffTable((string type, string name)[] staff) =>
        staff.Length == 0
            ? string.Empty
            : "<div class=\"mb-4\"><div class=\"bg-light border p-2\">DERS ÖĞRETİM ÜYELERİ</div><table class=\"table\"><thead><tr>" +
              "<th>Öğretim Üye Tipi</th><th>Adı Soyadı</th></tr></thead><tbody>" +
              string.Concat(staff.Select(x => $"<tr><td> {x.type} </td><td class=\"text-uppercase\"> {x.name} </td></tr>")) +
              "</tbody></table></div>";

    private static string OutcomeTable(string[] outcomes) =>
        "<div class=\"mb-4\"><div class=\"bg-light border p-2 text-uppercase\">Ders Öğrenim Çıktıları</div><table class=\"table\">" +
        "<thead><tr><th>NO</th><th>DERS ÖĞRENİM ÇIKTILARI</th></tr></thead><tbody>" +
        string.Concat(outcomes.Select((o, i) => $"<tr><td class=\"text-center\"> {i + 1} </td><td><div> {o} </div></td></tr>")) +
        "</tbody></table></div>";
}
