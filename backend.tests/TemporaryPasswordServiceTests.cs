using SelcukSDS.Api.Common;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Tests;

public class TemporaryPasswordServiceTests
{
    private readonly IPasswordHasher _hasher = new BCryptPasswordHasher(workFactor: 4);

    [Fact]
    public void Generate_returns_policy_compliant_unique_passwords()
    {
        var service = new TemporaryPasswordService(_hasher);
        var passwords = Enumerable.Range(0, 200).Select(_ => service.Generate()).ToList();

        Assert.Equal(passwords.Count, passwords.Distinct().Count());
        Assert.All(passwords, p =>
        {
            Assert.Equal(TemporaryPasswordService.Length, p.Length);
            Assert.Null(PasswordRules.Validate(p));
            Assert.Contains(p, char.IsUpper);
            Assert.Contains(p, char.IsLower);
            Assert.Contains(p, char.IsDigit);
            Assert.DoesNotContain(p, c => "0O1lI".Contains(c));
        });
    }

    [Fact]
    public void IssueTo_stores_only_hash_sets_flags_expiry_and_new_stamp()
    {
        var service = new TemporaryPasswordService(_hasher);
        var user = new User { Email = "a@selcuk.edu.tr", PasswordHash = "old" };
        var oldStamp = user.SecurityStamp;
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

        var plain = service.IssueTo(user, now);

        Assert.NotEqual(plain, user.PasswordHash);
        Assert.True(_hasher.Verify(plain, user.PasswordHash));
        Assert.True(user.MustChangePassword);
        Assert.Equal(now.AddHours(72), user.TempPasswordExpiresAt);
        Assert.NotEqual(oldStamp, user.SecurityStamp);
    }
}
