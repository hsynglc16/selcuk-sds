using System.ComponentModel.DataAnnotations.Schema;

namespace SelcukSDS.Api.Domain.Entities;

/// <summary>
/// Optik okuyucu satır düzeni şablonu. Tüm indisler 1 tabanlıdır (1'den başlar) ve bitiş indisi dahildir.
/// Cevaplar <see cref="AnswersStart"/> indisinden başlar ve <see cref="QuestionCount"/> soru kadar sürer.
/// </summary>
public class OpticalFormSetting
{
    public int Id { get; set; }

    public string Name { get; set; } = "Selçuk Standart Optik Form";

    public bool IsActive { get; set; } = true;

    public int StudentNoStart { get; set; } = 1;
    public int StudentNoEnd { get; set; } = 9;

    public int ExamTypeCol { get; set; } = 10;

    public int FullNameStart { get; set; } = 11;
    public int FullNameEnd { get; set; } = 40;

    public int BookletCol { get; set; } = 41;

    public int AnswersStart { get; set; } = 42;
    public int QuestionCount { get; set; } = 25;

    [NotMapped]
    public int AnswersEnd => AnswersStart + Math.Max(1, QuestionCount) - 1;

    [NotMapped]
    public int ExamTypeStart
    {
        get => ExamTypeCol;
        set => ExamTypeCol = value;
    }

    [NotMapped]
    public int ExamTypeEnd
    {
        get => ExamTypeCol;
        set => ExamTypeCol = value;
    }

    [NotMapped]
    public int BookletStart
    {
        get => BookletCol;
        set => BookletCol = value;
    }

    [NotMapped]
    public int BookletEnd
    {
        get => BookletCol;
        set => BookletCol = value;
    }
}
