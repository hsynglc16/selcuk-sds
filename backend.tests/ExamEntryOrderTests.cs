using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>Exams of an offering are entered in order: Midterm → Final → Makeup.</summary>
public class ExamEntryOrderTests
{
    private static OfferingsController Offerings(OrgFixture f)
    {
        var user = new FakeCurrentUser(f.ResponsibleId);
        var audit = new AuditLogger(f.Db, user);
        return new OfferingsController(f.Db, new AccessScopeService(f.Db, user), user, audit,
            new ScoringService(f.Db, new FileParsingService(), NullLogger<ScoringService>.Instance),
            new OutcomeSetService(f.Db, audit, user), NullLogger<OfferingsController>.Instance);
    }

    private static Task<ActionResult<ExamSummaryDto>> Create(OrgFixture f, ExamType type) =>
        Offerings(f).CreateOrGetExam(f.ActiveOfferingId, new CreateExamRequest { ExamType = type }, default);

    private static async Task CompleteAsync(OrgFixture f, ExamType type)
    {
        var exam = await f.Db.Exams.SingleAsync(e => e.OfferingId == f.ActiveOfferingId && e.ExamType == type);
        exam.IsCompleted = true;
        await f.Db.SaveChangesAsync();
    }

    private static bool Exists(OrgFixture f, ExamType type) =>
        f.Db.Exams.Any(e => e.OfferingId == f.ActiveOfferingId && e.ExamType == type);

    [Fact]
    public async Task Final_is_refused_until_midterm_entry_is_completed()
    {
        var f = await OrgFixture.CreateAsync();

        var refused = await Create(f, ExamType.Final);

        Assert.Equal(409, Assert.IsType<ObjectResult>(refused.Result).StatusCode);
        Assert.False(Exists(f, ExamType.Final));

        await CompleteAsync(f, ExamType.Midterm);
        var created = await Create(f, ExamType.Final);

        Assert.IsType<OkObjectResult>(created.Result);
        Assert.True(Exists(f, ExamType.Final));
    }

    [Fact]
    public async Task Makeup_is_refused_until_final_entry_is_completed()
    {
        var f = await OrgFixture.CreateAsync();
        await CompleteAsync(f, ExamType.Midterm);
        await Create(f, ExamType.Final);

        var refused = await Create(f, ExamType.Makeup);

        Assert.Equal(409, Assert.IsType<ObjectResult>(refused.Result).StatusCode);
        Assert.False(Exists(f, ExamType.Makeup));

        await CompleteAsync(f, ExamType.Final);
        var created = await Create(f, ExamType.Makeup);

        Assert.IsType<OkObjectResult>(created.Result);
        Assert.True(Exists(f, ExamType.Makeup));
    }
}
