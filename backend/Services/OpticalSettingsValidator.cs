using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services;

public static class OpticalSettingsValidator
{
    /// <summary>
    /// 1 tabanlı, bitiş dahil alan indislerini doğrular: başlangıç &lt;= bitiş, alanlar çakışmaz
    /// ve cevap bölgesi diğer tüm alanlardan sonra başlar.
    /// </summary>
    public static IReadOnlyList<string> Validate(OpticalFormSetting s)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(s.Name))
        {
            errors.Add("Form adı boş olamaz.");
        }

        var fields = new (string Name, int Start, int End)[]
        {
            ("Öğrenci No", s.StudentNoStart, s.StudentNoEnd),
            ("Sınav Türü", s.ExamTypeCol, s.ExamTypeCol),
            ("Ad Soyad", s.FullNameStart, s.FullNameEnd),
            ("Kitapçık Türü", s.BookletCol, s.BookletCol)
        };

        foreach (var (name, start, end) in fields)
        {
            if (start < 1 || end < 1)
            {
                errors.Add($"{name}: indisler 1 veya daha büyük olmalıdır.");
            }

            if (start > end)
            {
                errors.Add($"{name}: başlangıç indisi ({start}) bitiş indisinden ({end}) büyük olamaz.");
            }
        }

        if (s.AnswersStart < 1)
        {
            errors.Add("Cevaplar: başlangıç indisi 1 veya daha büyük olmalıdır.");
        }

        if (s.QuestionCount < 1)
        {
            errors.Add("Cevaplar: soru sayısı en az 1 olmalıdır.");
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        for (var i = 0; i < fields.Length; i++)
        {
            for (var j = i + 1; j < fields.Length; j++)
            {
                var a = fields[i];
                var b = fields[j];
                if (a.Start <= b.End && b.Start <= a.End)
                {
                    errors.Add($"{a.Name} ({a.Start}-{a.End}) ile {b.Name} ({b.Start}-{b.End}) alanları çakışıyor.");
                }
            }
        }

        var lastFieldEnd = fields.Max(f => f.End);
        if (s.AnswersStart <= lastFieldEnd)
        {
            errors.Add($"Cevaplar başlangıç indisi ({s.AnswersStart}) diğer alanların bitişinden ({lastFieldEnd}) büyük olmalıdır.");
        }

        return errors;
    }
}
