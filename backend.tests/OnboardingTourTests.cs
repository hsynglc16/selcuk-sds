using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Controllers;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Access;
using SelcukSDS.Tests.TestSupport;

namespace SelcukSDS.Tests;

/// <summary>İlk giriş turu: "Bir daha gösterme" tercihi backend'de kullanıcıya kaydedilir.</summary>
public class OnboardingTourTests
{
    private static MeController Me(OrgFixture f, int actorId) =>
        new(f.Db, new AccessScopeService(f.Db, new FakeCurrentUser(actorId)), new FakeCurrentUser(actorId));

    [Fact]
    public async Task New_user_has_the_tour_enabled_in_profile()
    {
        var f = await OrgFixture.CreateAsync();

        var profile = Assert.IsType<MeProfileDto>(Assert.IsType<OkObjectResult>((await Me(f, f.ResponsibleId).Profile(default)).Result).Value);

        Assert.False(profile.User.OnboardingTourHidden);
    }

    [Fact]
    public async Task Hiding_the_tour_is_saved_only_for_the_caller_and_can_be_turned_back_on()
    {
        var f = await OrgFixture.CreateAsync();

        var hidden = await Me(f, f.ResponsibleId).UpdateOnboardingTour(new UpdateOnboardingTourRequest { Hidden = true }, default);
        Assert.True(Assert.IsType<UserInfoDto>(Assert.IsType<OkObjectResult>(hidden.Result).Value).OnboardingTourHidden);

        Assert.True((await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).OnboardingTourHidden);
        Assert.Equal(1, await f.Db.Users.CountAsync(u => u.OnboardingTourHidden));

        var profile = Assert.IsType<MeProfileDto>(Assert.IsType<OkObjectResult>((await Me(f, f.ResponsibleId).Profile(default)).Result).Value);
        Assert.True(profile.User.OnboardingTourHidden);

        await Me(f, f.ResponsibleId).UpdateOnboardingTour(new UpdateOnboardingTourRequest { Hidden = false }, default);
        Assert.False((await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == f.ResponsibleId)).OnboardingTourHidden);
    }

    [Fact]
    public async Task Login_response_carries_the_saved_preference()
    {
        var f = await OrgFixture.CreateAsync();
        var hasher = new BCryptPasswordHasher(workFactor: 4);
        var user = await f.Db.Users.SingleAsync(u => u.Id == f.AssistantId);
        user.PasswordHash = hasher.Hash("Sifre2026x");
        user.OnboardingTourHidden = true;
        await f.Db.SaveChangesAsync();
        var auth = new AuthService(f.Db, hasher,
            new JwtTokenService(Options.Create(new JwtOptions { Key = "test-signing-key-test-signing-key-123456" })),
            NullLogger<AuthService>.Instance);

        var login = await auth.LoginAsync(new LoginRequest { Email = user.Email, Password = "Sifre2026x" });

        Assert.True(login.IsSuccess);
        Assert.True(login.Value!.User.OnboardingTourHidden);
    }
}
