namespace SelcukSDS.Api.Common;

public static class AcademicYearFormat
{
    /// <summary>Geçerliyse null, değilse hata mesajı döner. Biçim: YYYY-YYYY, ardışık yıllar.</summary>
    public static string? Validate(string academicYear)
    {
        var parts = academicYear.Trim().Split('-');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var start) || !int.TryParse(parts[1], out var end))
        {
            return "Akademik yıl YYYY-YYYY biçiminde olmalıdır (örn. 2026-2027).";
        }

        if (end != start + 1)
        {
            return "Akademik yılın ikinci kısmı ilk kısmın bir fazlası olmalıdır (örn. 2026-2027).";
        }

        return start is < 2000 or > 2100 ? "Akademik yıl 2000-2100 aralığında olmalıdır." : null;
    }
}
