using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

/// <summary>A component as submitted by the plan editor. ReplacesIndex points into the same list.</summary>
public sealed record PlanComponentInput(
    int? Id, string Name, AssessmentComponentType Type, int Weight, int? ReplacesIndex,
    int? ParentIndex = null, int GroupWeight = 0);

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

    /// <summary>Bir sınav grubunun (Vize/Final) içine alınabilecek bileşen türleri.</summary>
    public static readonly IReadOnlySet<AssessmentComponentType> GroupableChildTypes = new HashSet<AssessmentComponentType>
    {
        AssessmentComponentType.Project,
        AssessmentComponentType.Homework,
        AssessmentComponentType.Lab,
        AssessmentComponentType.Quiz
    };

    /// <summary>Plan düzeyinde izin verilen en yüksek bonus sınırı (puan).</summary>
    public const decimal MaxBonusPoints = 20m;

    /// <summary>Counts toward the top-level 100% split (not a replacer, not a group member, not bonus).</summary>
    public static bool IsTopLevel(PlanComponentInput c) =>
        c.ReplacesIndex is null && c.ParentIndex is null && c.Type != AssessmentComponentType.Bonus;

    public static IReadOnlyList<string> Validate(IReadOnlyList<PlanComponentInput> components, decimal bonusMaxPoints = 0m)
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

        // Değerlendirme grupları: alt bileşen yalnızca Vize/Final grubuna bağlanır, grup içi ağırlıklar toplamı 100 olmalıdır.
        for (var i = 0; i < components.Count; i++)
        {
            var c = components[i];
            if (c.ParentIndex is not int parent)
            {
                continue;
            }

            if (!GroupableChildTypes.Contains(c.Type))
            {
                errors.Add($"Yalnızca proje, ödev, uygulama ve kısa sınav bileşenleri bir sınav grubuna dahil edilebilir ('{c.Name}').");
            }
            else if (parent < 0 || parent >= components.Count || parent == i)
            {
                errors.Add($"'{c.Name}' geçersiz bir gruba bağlanmış.");
            }
            else if (components[parent].Type is not (AssessmentComponentType.Midterm or AssessmentComponentType.Final)
                     || components[parent].ParentIndex is not null)
            {
                errors.Add($"'{c.Name}' yalnızca Ara sınav (Vize) veya Final grubuna dahil edilebilir.");
            }

            if (c.GroupWeight is < 1 or > 99)
            {
                errors.Add($"'{c.Name}' bileşeninin grup içi ağırlığı 1–99 arasında olmalıdır.");
            }
        }

        for (var i = 0; i < components.Count; i++)
        {
            var children = components.Where(c => c.ParentIndex == i).ToList();
            if (children.Count == 0)
            {
                continue;
            }

            var head = components[i];
            if (head.GroupWeight is < 1 or > 99)
            {
                errors.Add($"'{head.Name}' grubunda sınavın kendi grup içi ağırlığı 1–99 arasında olmalıdır.");
            }

            var groupTotal = head.GroupWeight + children.Sum(c => c.GroupWeight);
            if (groupTotal != 100)
            {
                errors.Add($"'{head.Name}' grubundaki grup içi ağırlıkların toplamı 100 olmalıdır (şu an {groupTotal}).");
            }
        }

        var bonusCount = components.Count(c => c.Type == AssessmentComponentType.Bonus);
        if (bonusCount > 1)
        {
            errors.Add("Planda en fazla bir bonus bileşeni olabilir.");
        }

        if (bonusCount > 0 && components.Any(c => c.Type == AssessmentComponentType.Bonus && (c.ParentIndex is not null || c.ReplacesIndex is not null)))
        {
            errors.Add("Bonus bileşeni bir gruba dahil edilemez ve başka bir bileşenin yerine geçemez.");
        }

        if (bonusMaxPoints < 0m || bonusMaxPoints > MaxBonusPoints)
        {
            errors.Add($"Bonus üst sınırı 0–{MaxBonusPoints:0} puan arasında olmalıdır.");
        }
        else if (bonusCount > 0 && bonusMaxPoints == 0m)
        {
            errors.Add("Bonus bileşeni varken bonus üst sınırı 0'dan büyük olmalıdır.");
        }

        var total = components.Where(IsTopLevel).Sum(c => c.Weight);
        if (total != 100)
        {
            errors.Add($"Dönem sonu ağırlıklarının toplamı 100 olmalıdır (şu an {total}). Bütünleme, grup içi bileşenler ve bonus bu toplamda sayılmaz.");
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
        AssessmentComponentType.Bonus => "Bonus (ek puan)",
        _ => type.ToString()
    };
}
