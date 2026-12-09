using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class InstructorNamesTests
{
    [Theory]
    [InlineData("DR. ÖĞRETİM ÜYESİ SEMA  SERVİ", "Sema Servi")]
    [InlineData("DOÇ.DR. ESMA  ERYILMAZ DOĞAN", "Esma Eryılmaz Doğan")]
    [InlineData("DOÇ. DR. ESMA ERYILMAZ DOĞAN", "Esma Eryılmaz Doğan")]
    [InlineData("PROF.DR. ADEM ALPASLAN ALTUN", "Adem Alpaslan Altun")]
    [InlineData("PROF. DR. ADEM ALPASLAN ALTUN", "Adem Alpaslan Altun")]
    [InlineData("ARŞ.GÖR.DR. MUSA  DOĞAN", "Musa Doğan")]
    [InlineData("ÖĞR.GÖR.DR. ABDULKERİM SAKA", "Abdulkerim Saka")]
    [InlineData("ÖĞR. GÖR. BAHAR KUNUL", "Bahar Kunul")]
    [InlineData("DR. ÖĞR. ÜYESİ İLKAY ÇINAR", "İlkay Çınar")]
    [InlineData("DR. DRAGAN IVANOV", "Dragan Ivanov")]
    [InlineData("Sema Servi", "Sema Servi")]
    public void Parse_strips_academic_titles_and_title_cases_in_turkish(string raw, string expected) =>
        Assert.Equal(expected, InstructorNames.Parse(raw)!.FullName);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("PROF.DR.")]
    public void Parse_returns_null_without_a_person_name(string? raw) => Assert.Null(InstructorNames.Parse(raw));

    [Fact]
    public void Match_key_ignores_case_whitespace_and_titles()
    {
        Assert.Equal(InstructorNames.MatchKey("Sema Servi"), InstructorNames.MatchKey("DR. ÖĞRETİM ÜYESİ SEMA  SERVİ"));
        Assert.Equal(InstructorNames.MatchKey("ilkay çınar"), InstructorNames.MatchKey("İLKAY ÇINAR"));
    }

    [Theory]
    [InlineData("Sema Servi", "sema.servi")]
    [InlineData("Esma Eryılmaz Doğan", "esma.eryilmaz.dogan")]
    [InlineData("İlkay Çınar", "ilkay.cinar")]
    [InlineData("Ülker Ali Özkan", "ulker.ali.ozkan")]
    public void Email_local_part_is_ascii_folded(string name, string expected) =>
        Assert.Equal(expected, InstructorNames.EmailLocalPart(name));

    [Theory]
    [InlineData(1, TermSeason.Fall, true)]
    [InlineData(2, TermSeason.Fall, false)]
    [InlineData(2, TermSeason.Spring, true)]
    [InlineData(7, TermSeason.Spring, false)]
    [InlineData(4, TermSeason.Summer, true)]
    [InlineData(null, TermSeason.Fall, true)]
    [InlineData(null, TermSeason.Spring, true)]
    public void Season_parity_selects_semesters(int? semester, TermSeason season, bool expected) =>
        Assert.Equal(expected, InstructorNames.MatchesSeason(semester, season));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(8, 4)]
    [InlineData(null, null)]
    public void Class_year_is_half_the_semester_rounded_up(int? semester, int? expected) =>
        Assert.Equal(expected, InstructorNames.ClassYear(semester));
}
