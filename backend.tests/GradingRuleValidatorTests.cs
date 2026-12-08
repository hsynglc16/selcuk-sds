using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class GradingRuleValidatorTests
{
    [Fact]
    public void DefaultRule_IsValid()
    {
        var errors = GradingRuleValidator.Validate(40, 60, GradingDefaults.LetterGradeRanges);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(40, 50)]
    [InlineData(50, 60)]
    [InlineData(0, 0)]
    public void WeightsNotSummingTo100_AreRejected(int midterm, int final)
    {
        var errors = GradingRuleValidator.Validate(midterm, final, GradingDefaults.LetterGradeRanges);
        Assert.Contains(errors, e => e.Contains("%100"));
    }

    [Fact]
    public void GapBetweenRanges_IsRejected()
    {
        var ranges = GradingDefaults.LetterGradeRanges
            .Select(r => r.Letter == "BA" ? r with { Min = 86 } : r) // BB üst 84, BA alt 86 → 85 açıkta
            .ToList();

        var errors = GradingRuleValidator.ValidateLetterRanges(ranges);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void MissingLetter_IsRejected()
    {
        var ranges = GradingDefaults.LetterGradeRanges.Where(r => r.Letter != "DC").ToList();

        var errors = GradingRuleValidator.ValidateLetterRanges(ranges);
        Assert.Contains(errors, e => e.Contains("DC"));
    }

    [Fact]
    public void RangesNotCoveringFullScale_AreRejected()
    {
        var ranges = GradingDefaults.LetterGradeRanges
            .Select(r => r.Letter == "AA" ? r with { Max = 99 } : r)
            .ToList();

        var errors = GradingRuleValidator.ValidateLetterRanges(ranges);
        Assert.Contains(errors, e => e.Contains("AA"));
    }

    [Fact]
    public void LetterGradeJson_RoundTrips()
    {
        var json = GradingDefaults.Serialize(GradingDefaults.LetterGradeRanges);
        var parsed = GradingDefaults.Deserialize(json);

        Assert.Equal(GradingDefaults.LetterGradeRanges, parsed);
        Assert.Contains("\"letter\":\"AA\"", json);
    }
}
