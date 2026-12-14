using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;

namespace SelcukSDS.Api.Controllers;

[Route("api/me")]
public sealed class MeController(AppDbContext db, IAccessScopeService access, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Menü ve ekran yetkileri için kullanıcının rolleri ve atandığı ders açılışları.</summary>
    [HttpGet("profile")]
    public async Task<ActionResult<MeProfileDto>> Profile(CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await AuthService.ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == userId)).FirstOrDefaultAsync(ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        var profile = await access.GetProfileAsync(ct);
        var headIds = profile.HeadOfDepartmentIds.ToList();
        var heads = await db.Departments.AsNoTracking()
            .Where(d => headIds.Contains(d.Id))
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentRefDto(d.Id, d.Code, d.Name))
            .ToListAsync(ct);

        var offerings = await db.OfferingStaff.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .OrderByDescending(s => s.Offering.Term.AcademicYear).ThenBy(s => s.Offering.Course.CourseCode)
            .Select(s => new MyOfferingDto(
                s.OfferingId, s.Offering.Course.CourseCode, s.Offering.Course.CourseName, s.Offering.TermId,
                s.Offering.Term.AcademicYear, s.Offering.Term.Season, s.Offering.Term.Status, s.Role))
            .ToListAsync(ct);

        return Ok(new MeProfileDto(user, profile.IsFacultyManagement, heads, offerings));
    }

    /// <summary>İlk giriş turunun "Bir daha gösterme" tercihini yalnızca oturumdaki kullanıcı için kaydeder.</summary>
    [HttpPut("onboarding-tour")]
    public async Task<ActionResult<UserInfoDto>> UpdateOnboardingTour([FromBody] UpdateOnboardingTourRequest request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        }

        if (user.OnboardingTourHidden != request.Hidden)
        {
            user.OnboardingTourHidden = request.Hidden;
            await db.SaveChangesAsync(ct);
        }

        return Ok(await AuthService.ProjectUserInfo(db.Users.AsNoTracking().Where(u => u.Id == userId)).FirstAsync(ct));
    }
}
