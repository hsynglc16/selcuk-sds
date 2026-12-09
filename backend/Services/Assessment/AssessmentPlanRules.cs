using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

/// <summary>A component as submitted by the plan editor. ReplacesIndex points into the same list.</summary>
public sealed record PlanComponentInput(int? Id, string Name, AssessmentComponentType Type, int Weight, int? ReplacesIndex);

/// <summary>Pure validation of an assessment plan (no I/O).</summary>
public static class AssessmentPlanRules
{
    /// <summary>Exam-backed component types; each may appear at most once because an offering has one exam per type.</summary>
    public static readonly IReadOnlySet<AssessmentComponentType> ExamBacked = new HashSet<AssessmentComponentType>
    {
        AssessmentComponentType.Midterm,
        AssessmentComponentType.Final,
        AssessmentComponentType.Makeup
    };

    public static IReadOnlyList<string> Validate(IReadOnlyList<PlanComponentInput> components)
    {
        var errors = new List<string>();
        if (components.Count == 0)
        {
            errors.Add("Planda en az bir bileşen olmalıdır.");
            return errors;
        }

        for (var i = 0; i < components.Count; i++)
        {
            var c = components[i];
            if (string.IsNullOrWhiteSpace(c.Name))
            {
                errors.Add($"{i + 1}. bileşenin adı boş olamaz.");
            }
            else if (c.Name.Trim().Length > 60)
            {
                errors.Add($"'{c.Name.Trim()}' adı 60 karakterden uzun olamaz.");
            }

            if (c.Weight is < 0 or > 100)
            {
                errors.Add($"'{c.Name}' ağırlığı 0–100 arasında olmalıdır.");
            }

            if (c.ReplacesIndex is int target)
            {
                if (c.Type != AssessmentComponentType.Makeup)
                {
                    errors.Add($"Yalnızca bütünleme bileşeni başka bir bileşenin yerine geçebilir ('{c.Name}').");
                }
                else if (target < 0 || target >= components.Count || target == i)
                {
                    errors.Add($"'{c.Name}' geçersiz bir bileşenin yerine geçiyor.");
                }
                else if (components[target].Type != AssessmentComponentType.Final)
                {
                    errors.Add("Bütünleme yalnızca final bileşeninin yerine geçebilir.");
                }
            }
            else if (c.Type == AssessmentComponentType.Makeup)
            {
                errors.Add("Bütünleme bileşeni bir final bileşeninin yerine geçmelidir.");
            }
        }

        var duplicateNames = components
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .GroupBy(c => c.Name.Trim(), StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), true))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);
        foreach (var name in duplicateNames)
        {
            errors.Add($"'{name}' adı birden fazla kez kullanılmış.");
        }

        foreach (var type in ExamBacked)
        {
            if (components.Count(c => c.Type == type) > 1)
            {
                errors.Add($"{TypeLabel(type)} bileşeni planda en fazla bir kez yer alabilir.");
            }
        }

        var total = components.Where(c => c.ReplacesIndex is null).Sum(c => c.Weight);
        if (total != 100)
        {
            errors.Add($"Ağırlıkların toplamı 100 olmalıdır (şu an {total}). Bütünleme toplamda sayılmaz.");
        }

        return errors;
    }

    public static string TypeLabel(AssessmentComponentType type) => type switch
    {
        AssessmentComponentType.Midterm => "Ara sınav (Vize)",
        AssessmentComponentType.Final => "Final",
        AssessmentComponentType.Makeup => "Bütünleme",
        AssessmentComponentType.Project => "Proje",
        AssessmentComponentType.Homework => "Ödev",
        AssessmentComponentType.Lab => "Uygulama / Lab",
        AssessmentComponentType.Quiz => "Kısa sınav",
        _ => type.ToString()
    };
}
