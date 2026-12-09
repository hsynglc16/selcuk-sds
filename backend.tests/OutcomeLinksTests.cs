using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class OutcomeLinksTests
{
    [Fact]
    public void Resolve_SplitsUnspecifiedQuestionEquallyAmongItsOutcomes()
    {
        var links = OutcomeLinks.Resolve([(1, [3], null), (2, [3, 4], null)]);

        Assert.Equal(50m, links[1].Single(l => l.QuestionNumber == 3).Share);
        Assert.Equal(50m, links[2].Single(l => l.QuestionNumber == 3).Share);
        Assert.Equal(100m, links[2].Single(l => l.QuestionNumber == 4).Share);
        Assert.All(links.Values.SelectMany(x => x), l => Assert.True(l.IsDefaultShare));
    }

    [Fact]
    public void Resolve_UsesExplicitShareAndGivesRemainderToOthers()
    {
        var json = OutcomeLinks.Serialize([new QuestionLinkInput { QuestionNumber = 3, Relation = OutcomeRelation.Primary, Share = 70 }], [3]);
        var links = OutcomeLinks.Resolve([(1, [3], json), (2, [3], null)]);

        var primary = links[1].Single();
        Assert.Equal(70m, primary.Share);
        Assert.Equal(OutcomeRelation.Primary, primary.Relation);
        Assert.False(primary.IsDefaultShare);
        Assert.Equal(30m, links[2].Single().Share);
    }

    [Fact]
    public void Validate_RejectsSharesAbove100ForOneQuestion()
    {
        var mappings = new List<OutcomeMappingInput>
        {
            new() { LearningOutcomeId = 1, MappedQuestionNumbers = [3], QuestionLinks = [new() { QuestionNumber = 3, Share = 70 }] },
            new() { LearningOutcomeId = 2, MappedQuestionNumbers = [3], QuestionLinks = [new() { QuestionNumber = 3, Share = 40 }] }
        };

        Assert.Contains("S3", OutcomeLinks.Validate(mappings));
        mappings[1].QuestionLinks![0].Share = 30;
        Assert.Null(OutcomeLinks.Validate(mappings));
    }

    [Fact]
    public void Serialize_IgnoresLinksForUnmappedQuestions()
    {
        Assert.Null(OutcomeLinks.Serialize([new QuestionLinkInput { QuestionNumber = 9, Share = 50 }], [3]));
    }
}
