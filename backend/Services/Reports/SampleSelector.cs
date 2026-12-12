using SelcukSDS.Api.Contracts;

namespace SelcukSDS.Api.Services.Reports;

public enum AchievementGroup
{
    High,
    Middle,
    Low
}

/// <summary>
/// Hoca geri bildirimi madde 6: yüksek, orta ve düşük başarı düzeylerini temsil eden öğrenci kağıtları. Öğretim elemanı
/// her gruptan kaç öğrenci seçileceğini belirler. Yüksek = en yüksek puanlılar, düşük = en düşük puanlılar,
/// orta = sınıf medyanına en yakın olanlar (aynı öğrenci iki grupta yer almaz). Sınava girmeyenler dahil edilmez.
/// </summary>
public static class SampleSelector
{
    public static IReadOnlyList<(AchievementGroup Group, StudentExamDetailDto Student)> Select(
        IReadOnlyList<StudentExamDetailDto> students, int high, int middle, int low)
    {
        var ranked = students.Where(s => s.FinalExamScore >= 0m)
            .OrderByDescending(s => s.FinalExamScore).ThenBy(s => s.StudentNumber, StringComparer.Ordinal)
            .ToList();
        var used = new HashSet<int>();
        var result = new List<(AchievementGroup, StudentExamDetailDto)>();

        foreach (var s in ranked.Take(Math.Max(0, high)))
        {
            used.Add(s.StudentId);
            result.Add((AchievementGroup.High, s));
        }

        var lows = ranked.AsEnumerable().Reverse().Where(s => !used.Contains(s.StudentId)).Take(Math.Max(0, low)).ToList();
        lows.ForEach(s => used.Add(s.StudentId));

        if (ranked.Count > 0 && middle > 0)
        {
            var scores = ranked.Select(s => s.FinalExamScore).OrderBy(x => x).ToList();
            var median = scores.Count % 2 == 1 ? scores[scores.Count / 2] : (scores[scores.Count / 2 - 1] + scores[scores.Count / 2]) / 2m;
            foreach (var s in ranked.Where(s => !used.Contains(s.StudentId))
                         .OrderBy(s => Math.Abs(s.FinalExamScore - median)).ThenByDescending(s => s.FinalExamScore)
                         .Take(middle)
                         .OrderByDescending(s => s.FinalExamScore))
            {
                used.Add(s.StudentId);
                result.Add((AchievementGroup.Middle, s));
            }
        }

        result.AddRange(lows.OrderByDescending(s => s.FinalExamScore).Select(s => (AchievementGroup.Low, s)));
        return result;
    }

    public static string Label(AchievementGroup g) => g switch
    {
        AchievementGroup.High => "Yüksek başarı",
        AchievementGroup.Middle => "Orta başarı",
        _ => "Düşük başarı"
    };

    /// <summary>KVKK: öğrenci numarası kısmen gizlenir (ör. 21******45).</summary>
    public static string MaskNumber(string number)
    {
        var n = number.Trim();
        return n.Length <= 4 ? new string('*', n.Length) : $"{n[..2]}{new string('*', n.Length - 4)}{n[^2..]}";
    }
}
