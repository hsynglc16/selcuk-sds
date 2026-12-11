using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Domain.Entities;

namespace SelcukSDS.Api.Services.Assessment;

/// <summary>Human-readable description of an assessment plan for reports and exports.</summary>
public static class PlanText
{
    public static string ColumnLabel(TermComponentColumnDto c, decimal bonusMax) => c switch
    {
        { ReplacesComponentId: not null } => $"{c.Name} (yerine geçer)",
        { Type: AssessmentComponentType.Bonus } => $"{c.Name} (ek puan, en fazla {bonusMax:0.##})",
        { ParentComponentId: not null } => $"{c.Name} (grup içi %{c.GroupWeight})",
        { GroupWeight: > 0 } => $"{c.Name} (grup içi %{c.GroupWeight})",
        _ => $"{c.Name} (%{c.Weight})"
    };

    /// <summary>One line per top-level group, e.g. "Vize grubu → dönem notuna %40: Vize %70 + Proje %20 + Quiz %10".</summary>
    public static List<string> Describe(IReadOnlyList<TermComponentColumnDto> components, decimal bonusMax)
    {
        var lines = new List<string>();
        foreach (var head in components.Where(c => c.ReplacesComponentId is null && c.ParentComponentId is null
                                                   && c.Type != AssessmentComponentType.Bonus))
        {
            var children = components.Where(c => c.ParentComponentId == head.Id).ToList();
            var replacer = components.FirstOrDefault(c => c.ReplacesComponentId == head.Id);
            var headText = replacer is null ? head.Name : $"{head.Name} (veya lehine ise {replacer.Name})";
            if (children.Count == 0)
            {
                lines.Add($"{headText}: dönem sonu notuna %{head.Weight}");
            }
            else
            {
                var parts = new List<string> { $"{headText} %{head.GroupWeight}" };
                parts.AddRange(children.Select(ch => $"{ch.Name} %{ch.GroupWeight}"));
                lines.Add($"{head.Name} grubu ({string.Join(" + ", parts)}): önce grup puanı hesaplanır, sonra dönem sonu notuna %{head.Weight} oranında yansır");
            }
        }

        var bonus = components.FirstOrDefault(c => c.Type == AssessmentComponentType.Bonus);
        if (bonus is not null)
        {
            lines.Add($"{bonus.Name}: ağırlıklı dönem puanına ayrıca eklenir; en fazla {bonusMax:0.##} puan, sonuç 100'ü geçemez");
        }

        return lines;
    }
}
