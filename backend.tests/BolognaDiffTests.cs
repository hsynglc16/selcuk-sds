using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests;

public class BolognaDiffTests
{
    private static BolognaListedCourse Listed(string code, string name = "Veri Yapıları", int? sem = 3, decimal? ects = 5m) =>
        new(code, name, sem, ects, CourseType.Compulsory, "1");

    private static CatalogSnapshot Catalog(int id, string code, string name = "Veri Yapıları", int? sem = 3, decimal? ects = 5m, bool active = true) =>
        new(id, code, name, sem, ects, CourseType.Compulsory, null, null, active);

    [Fact]
    public void Matches_by_normalized_code_and_classifies_new_changed_unchanged_removed()
    {
        var result = BolognaDiff.MatchList(
            [Listed("3301 151"), Listed("3301152", sem: 4), Listed("3301999")],
            [Catalog(1, "3301151"), Catalog(2, "3301152"), Catalog(3, "3301500")]);

        var byCode = result.Items.ToDictionary(i => i.Listed.Code);
        Assert.Equal(ImportChangeKind.Unchanged, byCode["3301151"].Kind);
        Assert.Equal(1, byCode["3301151"].Match!.CourseId);
        Assert.Equal(ImportChangeKind.Changed, byCode["3301152"].Kind);
        Assert.Equal(ImportChangeKind.New, byCode["3301999"].Kind);
        Assert.Equal([3], result.Removed.Select(r => r.CourseId));
    }

    [Fact]
    public void Name_case_and_whitespace_differences_are_not_changes()
    {
        var result = BolognaDiff.MatchList([Listed("3301151", "  VERİ   YAPILARI ")], [Catalog(1, "3301151", "Veri Yapıları")]);
        Assert.Equal(ImportChangeKind.Unchanged, result.Items[0].Kind);
    }

    [Fact]
    public void Inactive_course_listed_again_is_changed_and_inactive_courses_are_not_removed_twice()
    {
        var result = BolognaDiff.MatchList([Listed("3301151")], [Catalog(1, "3301151", active: false), Catalog(2, "3301152", active: false)]);
        Assert.Equal(ImportChangeKind.Changed, result.Items[0].Kind);
        Assert.Empty(result.Removed);
    }

    [Fact]
    public void Duplicate_codes_are_unmatched_and_blocked()
    {
        var result = BolognaDiff.MatchList([Listed("3301151"), Listed("3301151", "Başka")], [Catalog(1, "3301151")]);
        Assert.All(result.Items, i =>
        {
            Assert.Null(i.Match);
            Assert.True(i.IsBlocked);
            Assert.NotNull(i.Warning);
        });
        Assert.Empty(result.Removed); // the catalog course is still listed, just ambiguously
    }

    [Fact]
    public void Outcome_comparison_ignores_spacing_and_case_but_not_order()
    {
        Assert.True(BolognaDiff.SameOutcomes(["Türev  alır", "Limit bulur"], ["TÜREV ALIR", "limit bulur "]));
        Assert.False(BolognaDiff.SameOutcomes(["A çıktısı", "B çıktısı"], ["B çıktısı", "A çıktısı"]));
        Assert.False(BolognaDiff.SameOutcomes(["A çıktısı"], ["A çıktısı", "B çıktısı"]));
    }

    [Fact]
    public void Detail_changes_hours_or_outcomes_turn_unchanged_into_changed()
    {
        var snapshot = new CatalogSnapshot(1, "3301151", "Veri Yapıları", 3, 5m, CourseType.Compulsory, 3, 0, true);
        var listed = Listed("3301151");
        Assert.Equal(ImportChangeKind.Unchanged, BolognaDiff.Classify(listed, snapshot, 3, 0, outcomesChanged: false));
        Assert.Equal(ImportChangeKind.Changed, BolognaDiff.Classify(listed, snapshot, 4, 0, outcomesChanged: false));
        Assert.Equal(ImportChangeKind.Changed, BolognaDiff.Classify(listed, snapshot, 3, 0, outcomesChanged: true));
        Assert.Equal(ImportChangeKind.New, BolognaDiff.Classify(listed, null, 3, 0, outcomesChanged: false));
    }

    [Fact]
    public void Ambiguous_catalog_codes_block_the_listed_row_and_are_not_reported_removed()
    {
        var result = BolognaDiff.MatchList(
            [Listed("BIL301")],
            [Catalog(1, "BIL-301"), Catalog(2, "BIL301"), Catalog(3, "BIL400")]);

        var item = Assert.Single(result.Items);
        Assert.Null(item.Match);
        Assert.True(item.IsBlocked);
        Assert.Equal("Katalogda bu kod birden fazla derse karşılık geliyor; önce katalogu düzeltin.", item.Warning);
        Assert.Equal([3], result.Removed.Select(r => r.CourseId));
    }

    [Fact]
    public void Null_incoming_hours_mean_unknown_and_are_not_a_change()
    {
        var snapshot = new CatalogSnapshot(1, "3301151", "Veri Yapıları", 3, 5m, CourseType.Compulsory, 4, 0, true);
        Assert.Equal(ImportChangeKind.Unchanged, BolognaDiff.Classify(Listed("3301151"), snapshot, null, null, outcomesChanged: false));
    }
}
