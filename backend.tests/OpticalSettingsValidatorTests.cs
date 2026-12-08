using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class OpticalSettingsValidatorTests
{
    [Fact]
    public void DefaultSettings_AreValid()
    {
        Assert.Empty(OpticalSettingsValidator.Validate(new OpticalFormSetting()));
    }

    [Fact]
    public void StartGreaterThanEnd_IsRejected()
    {
        var settings = new OpticalFormSetting { StudentNoStart = 10, StudentNoEnd = 9 };
        Assert.Contains(OpticalSettingsValidator.Validate(settings), e => e.Contains("Öğrenci No"));
    }

    [Fact]
    public void OverlappingFields_AreRejected()
    {
        var settings = new OpticalFormSetting { StudentNoStart = 1, StudentNoEnd = 10 }; // Sınav türü 10 ile çakışır
        Assert.Contains(OpticalSettingsValidator.Validate(settings), e => e.Contains("çakışıyor"));
    }

    [Fact]
    public void AnswersStartingInsideAnotherField_IsRejected()
    {
        var settings = new OpticalFormSetting { AnswersStart = 41 }; // Kitapçık 41 ile çakışır
        Assert.Contains(OpticalSettingsValidator.Validate(settings), e => e.Contains("Cevaplar"));
    }
}
