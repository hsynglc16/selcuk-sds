using SelcukSDS.Api.Domain;

namespace SelcukSDS.Api.Common;

public static class TermLabels
{
    public static string Season(TermSeason season) => season switch
    {
        TermSeason.Fall => "Güz",
        TermSeason.Spring => "Bahar",
        TermSeason.Summer => "Yaz",
        _ => season.ToString()
    };

    public static string Format(string academicYear, TermSeason season) => $"{academicYear} {Season(season)}";
}
