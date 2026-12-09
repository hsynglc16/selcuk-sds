using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class StaffDirectoryParserTests
{
    private static string Card(string title, string name, string? email, string location, string slug) => $"""
        <li class="phone-dir-card">
          <div class="phone-dir-card__main">
            <h2 class="phone-dir-card__name">
              <a href="/icerik/personelbilgi/{slug}" class="phone-dir-card__name-link">
                <span class="phone-dir-card__inline-unvan">{title}</span> {name}
              </a>
            </h2>
            {(email is null ? "" : $"<a href=\"mailto:{email}\" class=\"phone-dir-card__email\">{email}</a>")}
            <div class="phone-dir-card__dept">Bilgisayar M&#xFC;hendisli&#x11F;i</div>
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
