using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class StaffDirectoryParserTests
{
    private static string Card(string title, string name, string? email, string location, string slug, string? role = null) => $"""
        <li class="phone-dir-card">
          <div class="phone-dir-card__main">
            <h2 class="phone-dir-card__name">
              <a href="/icerik/personelbilgi/{slug}" class="phone-dir-card__name-link">
                <span class="phone-dir-card__inline-unvan">{title}</span> {name}
              </a>
            </h2>
            {(email is null ? "" : $"<a href=\"mailto:{email}\" class=\"phone-dir-card__email\">{email}</a>")}
            <div class="phone-dir-card__dept">Bilgisayar M&#xFC;hendisli&#x11F;i</div>
            {(role is null ? "" : $"<div class=\"phone-dir-card__role\">({role})</div>")}
            <div class="phone-dir-card__location">{location}</div>
          </div>
        </li>
        """;

    [Fact]
    public void Parses_title_name_email_profile_and_location()
    {
        var html = "<ul>" + Card("Do&#xE7;. Dr.", "AY&#x15E;E  &#xD6;RNEK", "AOrnek@Selcuk.edu.tr", "Teknoloji Fak&#xFC;ltesi", "aornek") + "</ul>";

        var entry = Assert.Single(StaffDirectoryParser.ParseUnitPage(html, "https://selcuk.edu.tr"));

        Assert.Equal(("Doç. Dr.", "Ayşe Örnek", "aornek@selcuk.edu.tr"), (entry.Title, entry.FullName, entry.Email));
        Assert.Equal("https://selcuk.edu.tr/icerik/personelbilgi/aornek", entry.ProfileUrl);
        Assert.Equal(("Bilgisayar Mühendisliği", "Teknoloji Fakültesi"), (entry.Unit, entry.Location));
    }

    [Theory]
    [InlineData("B&#xF6;l&#xFC;m Ba&#x15F;kan&#x131; - Bilgisayar Donan&#x131;m&#x131; A.B.D. Ba&#x15F;kan&#x131;", "Teknoloji Fakültesi", false, true)]
    [InlineData("Dekan - Bilgisayar Bilimleri A.B.D. Ba&#x15F;kan&#x131;", "Teknoloji Fakültesi", true, false)]
    [InlineData("DEKAN", "Teknoloji Fakültesi", true, false)]
    [InlineData("B&#xF6;l&#xFC;m Ba&#x15F;kan Yard&#x131;mc&#x131;s&#x131;", "Teknoloji Fakültesi", false, false)]
    [InlineData("Dekan Yard&#x131;mc&#x131;s&#x131;", "Teknoloji Fakültesi", false, false)]
    [InlineData("Bilgisayar Yaz&#x131;l&#x131;m&#x131; A.B.D. Ba&#x15F;kan&#x131;", "Teknoloji Fakültesi", false, false)]
    [InlineData("B&#xF6;l&#xFC;m Ba&#x15F;kan&#x131;", "Mühendislik ve Doğa Bilimleri Fakültesi", false, false)]
    [InlineData(null, "Teknoloji Fakültesi", false, false)]
    public void Reads_the_duty_and_recognises_only_the_technology_dean_and_department_heads(
        string? role, string location, bool dean, bool head)
    {
        var entry = Assert.Single(StaffDirectoryParser.ParseUnitPage(
            Card("Prof. Dr.", "DENEME K&#x130;&#x15E;&#x130;", "deneme@selcuk.edu.tr", location, "deneme", role), "https://selcuk.edu.tr"));

        if (role is not null) Assert.False(entry.Role!.StartsWith('('));
        Assert.Equal((dean, head),
            (StaffDirectoryParser.IsTechnologyDean(entry), StaffDirectoryParser.IsTechnologyDepartmentHead(entry)));
    }

    [Fact]
    public void Skips_cards_without_a_valid_email()
    {
        var html = Card("Prof. Dr.", "MEHMET DENEME", null, "Teknoloji Fakültesi", "md")
                   + Card("Prof. Dr.", "ALİ DENEME", "not-an-email", "Teknoloji Fakültesi", "ad");

        Assert.Empty(StaffDirectoryParser.ParseUnitPage(html, "https://selcuk.edu.tr"));
    }

    [Fact]
    public void Index_matches_bologna_names_and_prefers_the_technology_faculty()
    {
        var entries = new[]
        {
            new StaffDirectoryEntry("Dr.", "Ayşe Örnek", "ayse.fen@selcuk.edu.tr", null, "Matematik", "Fen Fakültesi"),
            new StaffDirectoryEntry("Dr.", "Ayşe Örnek", "ayse.tek@selcuk.edu.tr", null, "Bilgisayar Mühendisliği", "Teknoloji Fakültesi"),
        };

        var index = StaffDirectoryParser.Index(entries);

        // Bologna writes "DR. ÖĞRETİM ÜYESİ AYŞE  ÖRNEK": titles and double spaces do not matter.
        var key = InstructorNames.MatchKey("DR. ÖĞRETİM ÜYESİ AYŞE  ÖRNEK");
        Assert.Equal("ayse.tek@selcuk.edu.tr", index[key].Email);
    }

    [Fact]
    public void Parses_unit_links_of_the_directory_index()
    {
        const string html = """<a href="/icerik/telefon-rehberi/birim/6465" class="x"> Bilgisayar M&#xFC;hendisli&#x11F;i </a>""";

        Assert.Equal(("6465", "Bilgisayar Mühendisliği"), Assert.Single(StaffDirectoryParser.ParseUnits(html)));
    }
}
