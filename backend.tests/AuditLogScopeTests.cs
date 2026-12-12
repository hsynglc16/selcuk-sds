using Microsoft.AspNetCore.Mvc;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Tests.TestSupport;
using Xunit;

namespace SelcukSDS.Tests;

/// <summary>Hoca geri bildirimi madde 8: log yetki hiyerarşisi ve yardımcının kendi kimliğiyle kaydedilmesi.</summary>
public class AuditLogScopeTests
{
    private static async Task<List<AuditLogDto>> ListAs(OrgFixture f, int userId, int? offeringId = null)
    {
        var controller = new AuditLogsController(f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(userId)));
        var result = await controller.List(null, null, null, null, null, offeringId);
        return ((PagedResult<AuditLogDto>)((OkObjectResult)result.Result!).Value!).Items.ToList();
    }

    [Fact]
    public async Task Responsible_sees_own_and_assistant_actions_assistant_sees_only_own()
    {
        var f = await OrgFixture.CreateAsync();
        new AuditLogger(f.Db, new FakeCurrentUser(f.AssistantId)).Record(AuditActions.AnswerKeySaved, nameof(Exam), f.ActiveExamId);
        new AuditLogger(f.Db, new FakeCurrentUser(f.ResponsibleId)).Record(AuditActions.ExamCompleted, nameof(Exam), f.ActiveExamId);
        new AuditLogger(f.Db, new FakeCurrentUser(f.OutsiderId)).Record(AuditActions.UserUpdated, nameof(User), 1);
        await f.Db.SaveChangesAsync();

        var responsible = await ListAs(f, f.ResponsibleId);
        Assert.Contains(responsible, a => a.ActorUserId == f.AssistantId && a.Action == AuditActions.AnswerKeySaved);
        Assert.Contains(responsible, a => a.ActorUserId == f.ResponsibleId);
        Assert.DoesNotContain(responsible, a => a.ActorUserId == f.OutsiderId);
        Assert.All(responsible.Where(a => a.EntityType == nameof(Exam)), a => Assert.Equal(f.ActiveOfferingId, a.OfferingId));

        var assistant = await ListAs(f, f.AssistantId);
        Assert.All(assistant, a => Assert.Equal(f.AssistantId, a.ActorUserId));

        var byCourse = await ListAs(f, f.ResponsibleId, f.ActiveOfferingId);
        Assert.Equal(2, byCourse.Count);
    }
}
